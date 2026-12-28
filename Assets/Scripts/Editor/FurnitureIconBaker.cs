using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;

// Renders each FurnitureData prefab into its layout editor sprites and assigns them:
//  - Grid sprites: orthographic top-down, framed exactly to the footprint, one 512px tile per cell
//  - Catalog sprite: orthographic isometric, fit into a square
// Run from "Robot Cafe/Bake All Furniture Icons", or right-click FurnitureData assets.
//
// MenuItem is fully qualified below because the game has its own global MenuItem class.
public static class FurnitureIconBaker
{
    public const string CatalogFolder = "Assets/Resources/Sprites/Catalog";
    public const string GridFolder = "Assets/Resources/Sprites/Grid";
    private const string CatalogPrefix = "CatIcon_";
    private const string GridPrefix = "GridIcon_";

    // Matches CafeLayoutManager.GridCellSize
    private const float CellSize = 1f;
    private const int PixelsPerCell = 512;
    private const int CatalogSize = 512;
    // Fraction of the catalog icon left empty on each side
    private const float CatalogPadding = 0.08f;

    // Game-style isometric, looking at the prefab's front (+Z) and +X side
    private static readonly Quaternion CatalogRotation = Quaternion.Euler(30f, 225f, 0f);
    // Straight down with screen-right = -X and screen-up = -Z, so columns (-X) run right and rows (+Z)
    // run down like the blueprint grid (see CafeLayoutManager.ConvertGridToWorldPosition), and the
    // prefab's back (-Z) is at the top, the way it faces in the world at rotation 0
    private static readonly Quaternion GridRotation = Quaternion.LookRotation(Vector3.down, Vector3.back);

    [UnityEditor.MenuItem("Robot Cafe/Bake All Furniture Icons")]
    private static void BakeAll()
    {
        IEnumerable<FurnitureData> all = AssetDatabase.FindAssets("t:FurnitureData")
            .Select(guid => AssetDatabase.LoadAssetAtPath<FurnitureData>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(data => data != null);
        Bake(all);
    }

    [UnityEditor.MenuItem("Assets/Robot Cafe/Bake Furniture Icons")]
    private static void BakeSelected() => Bake(Selection.GetFiltered<FurnitureData>(SelectionMode.Assets));

    [UnityEditor.MenuItem("Assets/Robot Cafe/Bake Furniture Icons", true)]
    private static bool BakeSelectedValidate() => Selection.GetFiltered<FurnitureData>(SelectionMode.Assets).Length > 0;

    [UnityEditor.MenuItem("CONTEXT/FurnitureData/Bake Icons")]
    private static void BakeFromInspector(MenuCommand command) => Bake(new[] { (FurnitureData)command.context });

    public static void Bake(IEnumerable<FurnitureData> items)
    {
        List<FurnitureData> list = items.ToList();
        Directory.CreateDirectory(CatalogFolder);
        Directory.CreateDirectory(GridFolder);

        // Render and write every PNG first, then import them in one batch and assign the sprites.
        // A null catalogPath or gridPaths means that icon was switched off and is left as it is.
        var baked = new List<(FurnitureData data, string catalogPath, List<string> gridPaths)>();
        try
        {
            using var stage = new IconStage();
            for (int i = 0; i < list.Count; i++)
            {
                FurnitureData data = list[i];
                if (EditorUtility.DisplayCancelableProgressBar("Baking Furniture Icons", data.name, (float)i / list.Count))
                    break;
                if (!data.bakeCatalogIcon && !data.bakeGridIcon)
                    continue;
                if (data.prefab == null)
                {
                    Debug.LogWarning($"FurnitureIconBaker: skipped {data.name}, it has no prefab.", data);
                    continue;
                }

                string baseName = data.name.StartsWith("FD_") ? data.name.Substring(3) : data.name;
                GameObject instance = stage.Spawn(data.prefab);
                try
                {
                    string catalogPath = null;
                    if (data.bakeCatalogIcon)
                    {
                        catalogPath = $"{CatalogFolder}/{CatalogPrefix}{baseName}.png";
                        WritePng(RenderCatalog(stage, instance), catalogPath);
                    }

                    List<string> gridPaths = null;
                    if (data.bakeGridIcon)
                    {
                        List<Texture2D> tiles = RenderGridTiles(stage, data);
                        gridPaths = new List<string>();
                        for (int t = 0; t < tiles.Count; t++)
                        {
                            string gridPath = $"{GridFolder}/{GridPrefix}{baseName}_{t}.png";
                            WritePng(tiles[t], gridPath);
                            gridPaths.Add(gridPath);
                        }
                        DeleteStaleGridTiles(baseName, tiles.Count);
                    }

                    baked.Add((data, catalogPath, gridPaths));
                }
                finally
                {
                    Object.DestroyImmediate(instance);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var (_, catalogPath, gridPaths) in baked)
            {
                if (catalogPath != null)
                    AssetDatabase.ImportAsset(catalogPath, ImportAssetOptions.ForceUpdate);
                foreach (string gridPath in gridPaths ?? Enumerable.Empty<string>())
                    AssetDatabase.ImportAsset(gridPath, ImportAssetOptions.ForceUpdate);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        foreach (var (data, catalogPath, gridPaths) in baked)
        {
            Undo.RecordObject(data, "Bake Furniture Icons");
            if (catalogPath != null)
                data.catalogSprite = AssetDatabase.LoadAssetAtPath<Sprite>(catalogPath);
            if (gridPaths != null)
                data.gridSprites = gridPaths.Select(path => AssetDatabase.LoadAssetAtPath<Sprite>(path)).ToList();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
        }

        Debug.Log($"FurnitureIconBaker: baked icons for {baked.Count} furniture item(s).");
    }

    private static Texture2D RenderCatalog(IconStage stage, GameObject instance)
    {
        Vector3 right = CatalogRotation * Vector3.right;
        Vector3 up = CatalogRotation * Vector3.up;

        // Project every visible renderer's bounds onto the camera plane to find the tightest square
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        bool any = false;
        foreach (Renderer renderer in VisibleRenderers(instance))
        {
            Bounds b = renderer.bounds;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents,
                    new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                float x = Vector3.Dot(corner, right);
                float y = Vector3.Dot(corner, up);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                any = true;
            }
        }
        if (!any)
        {
            minX = minY = -0.5f;
            maxX = maxY = 0.5f;
        }

        Vector3 focus = right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f);
        float halfSize = Mathf.Max(maxX - minX, maxY - minY) * 0.5f / (1f - 2f * CatalogPadding);
        return stage.Capture(CatalogRotation, focus, halfSize, CatalogSize, CatalogSize);
    }

    private static List<Texture2D> RenderGridTiles(IconStage stage, FurnitureData data)
    {
        // Same order GridSlot.AttemptItemSlot reads gridSprites in: root cell, then one per gridOffsets entry
        var cells = new List<GridCoord> { new GridCoord() };
        if (data.gridOffsets != null)
            cells.AddRange(data.gridOffsets);

        int minCol = cells.Min(c => c.col), maxCol = cells.Max(c => c.col);
        int minRow = cells.Min(c => c.row), maxRow = cells.Max(c => c.row);
        int cols = maxCol - minCol + 1;
        int rows = maxRow - minRow + 1;

        // The prefab origin sits at the root cell's center; columns run toward -X and rows toward +Z
        var focus = new Vector3(-(minCol + maxCol) * 0.5f * CellSize, 0f, (minRow + maxRow) * 0.5f * CellSize);
        Texture2D sheet = stage.Capture(GridRotation, focus, rows * CellSize * 0.5f, cols * PixelsPerCell, rows * PixelsPerCell);

        var tiles = new List<Texture2D>();
        foreach (GridCoord cell in cells)
        {
            // Texture y runs bottom-up while rows run down the screen
            int x = (cell.col - minCol) * PixelsPerCell;
            int y = (maxRow - cell.row) * PixelsPerCell;
            var tile = new Texture2D(PixelsPerCell, PixelsPerCell, TextureFormat.RGBA32, false);
            tile.SetPixels(sheet.GetPixels(x, y, PixelsPerCell, PixelsPerCell));
            tile.Apply();
            if (tile.GetPixels32().All(p => p.a == 0))
                Debug.LogWarning($"FurnitureIconBaker: {data.name} has nothing in footprint cell (col {cell.col}, row {cell.row}). " +
                    "Check that the prefab's geometry matches its gridOffsets.", data);
            tiles.Add(tile);
        }
        Object.DestroyImmediate(sheet);
        return tiles;
    }

    // Removes tiles left over from a previous bake when an item's footprint shrinks
    private static void DeleteStaleGridTiles(string baseName, int tileCount)
    {
        var tilePattern = new Regex($"^{Regex.Escape(GridPrefix + baseName)}_(\\d+)\\.png$");
        foreach (string file in Directory.GetFiles(GridFolder, GridPrefix + baseName + "_*.png"))
        {
            Match match = tilePattern.Match(Path.GetFileName(file));
            if (match.Success && int.Parse(match.Groups[1].Value) >= tileCount)
                AssetDatabase.DeleteAsset($"{GridFolder}/{Path.GetFileName(file)}");
        }
    }

    private static void WritePng(Texture2D texture, string path)
    {
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
    }

    private static bool IsEffectRenderer(Renderer renderer) =>
        renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer || renderer is VFXRenderer;

    private static IEnumerable<Renderer> VisibleRenderers(GameObject instance) =>
        instance.GetComponentsInChildren<Renderer>()
            .Where(renderer => renderer.enabled && !IsEffectRenderer(renderer));

    // Isolated preview scene with its own camera and lights, so baking never touches open scenes
    // and every icon gets identical lighting
    private sealed class IconStage : System.IDisposable
    {
        // Far enough to clear any furniture, close enough to stay inside the URP shadow distance
        private const float CameraDistance = 20f;
        private const int Supersampling = 2;
        private static readonly Color AmbientColor = new Color(0.45f, 0.45f, 0.5f);

        private readonly Scene scene;
        private readonly Camera camera;
        private readonly Light keyLight;
        private readonly Light fillLight;

        public IconStage()
        {
            scene = EditorSceneManager.NewPreviewScene();

            var cameraObject = new GameObject("IconCamera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = scene;
            camera.orthographic = true;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = CameraDistance * 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            // URP's HDR color buffer (R11G11B10) has no alpha channel, which would lose the transparent background
            camera.allowHDR = false;
            camera.allowMSAA = false;
            UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
            // Post-processing (Bloom, tonemapping) also overwrites alpha
            cameraData.renderPostProcessing = false;
            cameraData.renderShadows = true;

            keyLight = CreateLight("KeyLight", 1.1f, LightShadows.Soft);
            fillLight = CreateLight("FillLight", 0.35f, LightShadows.None);
        }

        public GameObject Spawn(GameObject prefab)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            // Matches CafeLayoutManager, which spawns at the root cell with only a yaw
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            foreach (ExcludeFromIconBake excluded in instance.GetComponentsInChildren<ExcludeFromIconBake>(true))
                excluded.gameObject.SetActive(false);
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (IsEffectRenderer(renderer))
                    renderer.enabled = false;
            }
            return instance;
        }

        public Texture2D Capture(Quaternion rotation, Vector3 focus, float orthographicSize, int width, int height)
        {
            camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * CameraDistance, rotation);
            camera.orthographicSize = orthographicSize;
            camera.aspect = (float)width / height;

            // Lights are placed relative to the camera so both views read the same: key from the upper left, fill from the right
            keyLight.transform.rotation = Quaternion.LookRotation(rotation * new Vector3(0.5f, -0.6f, 1f));
            fillLight.transform.rotation = Quaternion.LookRotation(rotation * new Vector3(-0.6f, -0.2f, 1f));

            Texture2D supersampled = RenderToTexture(width * Supersampling, height * Supersampling, Color.clear);
            if (IsEmpty(supersampled))
                LogEmptyCapture(width, height);

            Texture2D texture = Downsample(supersampled, Supersampling);
            Object.DestroyImmediate(supersampled);
            Unpremultiply(texture);
            return texture;
        }

        // Renders without MSAA: ReadPixels from a multisampled target comes back blank on some
        // backends (Metal), so edges are smoothed by rendering larger and averaging down instead
        private Texture2D RenderToTexture(int width, int height, Color background)
        {
            var descriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24)
            {
                msaaSamples = 1,
                sRGB = true,
            };
            RenderTexture target = RenderTexture.GetTemporary(descriptor);
            camera.targetTexture = target;
            camera.backgroundColor = background;

            // Preview scenes share the active scene's RenderSettings unless overridden for the render
            Unsupported.SetOverrideLightingSettings(scene);
            try
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = AmbientColor;
                var ambientProbe = new SphericalHarmonicsL2();
                ambientProbe.AddAmbientLight(AmbientColor);
                RenderSettings.ambientProbe = ambientProbe;
                RenderSettings.sun = keyLight;
                camera.Render();
            }
            finally
            {
                Unsupported.RestoreOverrideLightingSettings();
            }

            RenderTexture previousActive = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previousActive;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            return texture;
        }

        // An empty capture means either the camera saw nothing or its output never reached the texture.
        // Re-rendering against an opaque background tells the two apart.
        private void LogEmptyCapture(int width, int height)
        {
            int rendererCount = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Renderer>())
                .Count(renderer => renderer.enabled);

            Texture2D probe = RenderToTexture(width, height, Color.magenta);
            bool backgroundReached = probe.GetPixel(0, 0).a > 0f;
            Object.DestroyImmediate(probe);

            string cause = backgroundReached
                ? "The camera renders, but none of the furniture is in view or drawing."
                : "Nothing the camera renders reaches the texture (render or readback path is failing).";
            Debug.LogWarning(
                $"FurnitureIconBaker: empty capture. {cause} Visible renderers in stage: {rendererCount}, " +
                $"camera at {camera.transform.position} looking {camera.transform.forward}, orthographic size {camera.orthographicSize}.");
        }

        private static bool IsEmpty(Texture2D texture) => texture.GetPixels32().All(p => p.a == 0);

        // Box filter; the pixels are still premultiplied here, so averaging them is correct
        private static Texture2D Downsample(Texture2D source, int factor)
        {
            int width = source.width / factor;
            int height = source.height / factor;
            Color32[] src = source.GetPixels32();
            var dst = new Color32[width * height];
            int samples = factor * factor;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int r = 0, g = 0, b = 0, a = 0;
                    for (int sy = 0; sy < factor; sy++)
                    {
                        for (int sx = 0; sx < factor; sx++)
                        {
                            Color32 p = src[(y * factor + sy) * source.width + x * factor + sx];
                            r += p.r; g += p.g; b += p.b; a += p.a;
                        }
                    }
                    dst[y * width + x] = new Color32((byte)(r / samples), (byte)(g / samples), (byte)(b / samples), (byte)(a / samples));
                }
            }
            var result = new Texture2D(width, height, TextureFormat.RGBA32, false);
            result.SetPixels32(dst);
            result.Apply();
            return result;
        }

        public void Dispose()
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }

        private Light CreateLight(string name, float intensity, LightShadows shadows)
        {
            var lightObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(lightObject, scene);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = intensity;
            light.shadows = shadows;
            return light;
        }

        // Anti-aliased edges are blended against the transparent black background, which darkens them;
        // dividing by alpha restores their true color so the sprites don't get dark fringes
        private static void Unpremultiply(Texture2D texture)
        {
            Color32[] pixels = texture.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                if (p.a == 0 || p.a == 255)
                    continue;
                p.r = (byte)Mathf.Min(255, p.r * 255 / p.a);
                p.g = (byte)Mathf.Min(255, p.g * 255 / p.a);
                p.b = (byte)Mathf.Min(255, p.b * 255 / p.a);
                pixels[i] = p;
            }
            texture.SetPixels32(pixels);
            texture.Apply();
        }
    }
}
