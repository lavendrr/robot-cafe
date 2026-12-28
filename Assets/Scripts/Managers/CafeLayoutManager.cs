using System.Collections.Generic;
using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[System.Serializable]
public class LevelLayout
{
    public List<CafeElement> elements = new List<CafeElement>();
    public (int rows, int cols) dimensions = (6, 10);
    public (int col, int row) deliveryTileCoords;
    public GameObject floorPrefab;
    public GameObject ceilingPrefab;
    public GameObject straightWallPrefab;
    public GameObject cornerWallPrefab;
    public FurnitureData deliveryTileData;
    public GameObject windowEndcapPrefab;
}

[ExecuteAlways]
public class CafeLayoutManager : MonoBehaviour
{
    public static CafeLayoutManager Instance { get; private set; }

    private bool _prevTestInEditor = false;
    private LevelLayout TestLayout = new LevelLayout();

    [SerializeField]
    public GameObject CafeRoot;
    public float GridCellSize = 1.0f;
    public bool TestInEditor = false;
    public CafeLayoutPreset activePreset;
    public GameObject deliveryWindowObject;

    void Start()
    {
        // If there is an instance, and it's not me, delete myself
        if (Instance != null && Instance != this)
        {
            Destroy(this);
        }
        else
        {
            Instance = this;
        }

        if (Application.isPlaying)
        {
            if (SaveManager.Instance.GetCafeLayout() == null)
            {
                Debug.LogError("No cafe layout found in SaveManager, spawning Starter preset.");
                SaveManager.Instance.SaveCafeLayout(CafeLayoutPresets.GetPreset("Starter"));
            }

            DestroyCafeFurniture();
            PopulateCafeLevel(SaveManager.Instance.GetCafeLayout());

            if (StateManager.Instance.GetCurrentState().GetType() == typeof(ShiftState) && OrderManager.Instance)
            {
                OrderManager.Instance.NewCustomer();
            }
        }
    }
    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private Vector3 ConvertGridToWorldPosition(int col, int row)
    {
        if (CafeRoot == null)
            return Vector3.zero;

        Vector3 rootPos = CafeRoot.transform.position;
        float worldX = rootPos.x - col * GridCellSize - GridCellSize / 2;
        float worldY = rootPos.y;
        float worldZ = rootPos.z + row * GridCellSize + GridCellSize / 2;
        return new Vector3(worldX, worldY, worldZ);
    }

    public void PopulateFloorTiles(LevelLayout layout)
    {
        // Instantiate floors to cover the entire area
        if (layout.floorPrefab == null)
        {
            Debug.LogError("FloorPrefab not assigned in CafeLayoutManager.");
            return;
        }

        for (int row = 0; row < layout.dimensions.rows; row++)
        {
            for (int col = 0; col < layout.dimensions.cols; col++)
            {
                Vector3 floorPosition = ConvertGridToWorldPosition(col, row);
                GameObject floorInstance = Instantiate(layout.floorPrefab, floorPosition, Quaternion.identity);
                floorInstance.name = $"Floor_{row}_{col}";
                if (CafeRoot != null)
                {
                    floorInstance.transform.SetParent(CafeRoot.transform);
                }
            }
        }
    }

    public void PopulateCeilingTiles(LevelLayout layout)
    {
        // Instantiate ceilings to cover the entire area
        if (layout.ceilingPrefab == null)
        {
            Debug.LogError("CeilingPrefab not assigned in CafeLayoutManager.");
            return;
        }

        for (int row = 0; row < layout.dimensions.rows; row++)
        {
            for (int col = 0; col < layout.dimensions.cols; col++)
            {
                Vector3 ceilingPosition = ConvertGridToWorldPosition(col, row);
                GameObject ceilingInstance = Instantiate(layout.ceilingPrefab, ceilingPosition, Quaternion.identity);
                ceilingInstance.name = $"Ceiling_{row}_{col}";
                if (CafeRoot != null)
                {
                    ceilingInstance.transform.SetParent(CafeRoot.transform);
                }
            }
        }
    }

    public void PopulateWalls(LevelLayout layout)
    {
        if (layout.straightWallPrefab == null || layout.cornerWallPrefab == null || layout.deliveryTileData.prefab == null
            || layout.windowEndcapPrefab == null)
        {
            Debug.LogError("Wall prefabs not assigned in CafeLayoutManager.");
            return;
        }

        int width = layout.dimensions.cols;
        int height = layout.dimensions.rows;

        CafeEdges.DeliveryWindow window = CafeEdges.GetDeliveryWindow(layout);
        bool InBounds(GridCoord c) => c.col >= 0 && c.col < width && c.row >= 0 && c.row < height;
        bool IsCornerCell(GridCoord c) => (c.col == 0 || c.col == width - 1) && (c.row == 0 || c.row == height - 1);
        bool Matches(GridCoord c, int col, int row) => c.col == col && c.row == row;

        // Filter out-of-bounds endcap tiles
        bool nearValid = InBounds(window.nearEndcap);
        bool farValid = InBounds(window.farEndcap);

        // Prevents the delivery window from being adjacent to a corner (no current support for corner window endcaps)
        if ((nearValid && IsCornerCell(window.nearEndcap)) || (farValid && IsCornerCell(window.farEndcap)))
        {
            Debug.LogError("Invalid Delivery Tile. A window endcap tile is a corner.");
            return;
        }

        for (int col = 0; col < width; col++)
        {
            for (int row = 0; row < height; row++)
            {
                // Check if the tile is an edge tile
                bool isLeftEdge = (col == 0);
                bool isRightEdge = (col == width - 1);
                bool isTopEdge = (row == 0);
                bool isBottomEdge = (row == height - 1);

                // Skip interior tiles
                if (!isLeftEdge && !isRightEdge && !isBottomEdge && !isTopEdge)
                    continue;

                // Check for corner tiles (two perpendicular edges at once)
                bool isCorner = (isLeftEdge || isRightEdge) && (isBottomEdge || isTopEdge);

                // Check if this is the delivery tile
                bool isDeliveryTile = window.cells.Exists(c => Matches(c, col, row));

                // If this is the delivery tile, handle instantiation (or error if it's a corner)
                if (isDeliveryTile)
                {
                    if (isCorner)
                    {
                        Debug.LogError("Invalid Delivery Tile. Tile is a corner cell.");
                        continue;
                    }

                    if (col != layout.deliveryTileCoords.col || row != layout.deliveryTileCoords.row)
                    {
                        // This is a delivery offset tile, we only want to instantiate on the root tile
                        continue;
                    }

                    Vector3 deliveryPos = ConvertGridToWorldPosition(col, row);
                    GameObject deliveryInstance = Instantiate(layout.deliveryTileData.prefab, deliveryPos, GridRotationToWorld(window.rotation));
                    deliveryInstance.name = $"DeliveryTile{col}_{row}";
                    deliveryWindowObject = deliveryInstance;
                    if (CafeRoot != null)
                        deliveryInstance.transform.SetParent(CafeRoot.transform);

                    continue;
                }

                bool isNearEndcap = nearValid && Matches(window.nearEndcap, col, row);
                bool isFarEndcap = farValid && Matches(window.farEndcap, col, row);
                bool isWindowAdj = isNearEndcap || isFarEndcap;

                GameObject wallPrefab;
                int rotation;

                if (isCorner)
                {
                    wallPrefab = layout.cornerWallPrefab;
                    rotation = CafeEdges.CornerRotation(col, row);
                }
                else
                {
                    wallPrefab = isWindowAdj ? layout.windowEndcapPrefab : layout.straightWallPrefab;
                    rotation = CafeEdges.EdgeRotation(col, row, width, height);
                }

                Vector3 wallPosition = ConvertGridToWorldPosition(col, row);
                GameObject wallInstance = Instantiate(wallPrefab, wallPosition, GridRotationToWorld(rotation));

                // The endcap beside the root cell is mirrored along the edge, which is the prefab's local X on every edge
                if (isNearEndcap)
                {
                    Vector3 s = wallInstance.transform.localScale;
                    s.x *= -1f;
                    wallInstance.transform.localScale = s;
                }

                if (isWindowAdj)
                {
                    wallInstance.name = isNearEndcap ? $"WindowEndcap_Near{col}_{row}" : $"WindowEndcap_Far{col}_{row}";
                }
                else
                {
                    wallInstance.name = isCorner ? $"Corner{col}_{row}" : $"Wall{col}_{row}";
                }

                if (CafeRoot != null)
                {
                    wallInstance.transform.SetParent(CafeRoot.transform);
                }
            }
        }
    }

    public void PopulateCafeLevel(LevelLayout cafeLayout)
    {
        if (cafeLayout == null)
        {
            Debug.LogError("Cannot populate cafe level: layout is null.");
            return;
        }

        // Validate only at runtime. The editor preview (DebouncedRebuild) already validates
        // before calling this, so gating on isPlaying avoids re-running the same checks in-editor.
        if (Application.isPlaying)
        {
            List<LayoutIssue> issues = CafeLayoutValidator.Validate(cafeLayout);
            if (CafeLayoutValidator.HasErrors(issues))
            {
                string details = string.Join("\n  - ", issues
                    .Where(i => i.severity == LayoutIssueSeverity.Error)
                    .Select(i => i.message));
                Debug.LogError($"Cannot populate cafe level; layout has errors:\n  - {details}");
                return;
            }
        }

        PopulateFloorTiles(cafeLayout);
        PopulateCeilingTiles(cafeLayout);
        PopulateWalls(cafeLayout);

        // Iterate through the saved layout and instantiate the furniture objects
        foreach (var element in cafeLayout.elements)
        {
            if (element.furnitureData == null)
            {
                continue;
            }
            GameObject furniturePrefab = element.furnitureData.prefab;
            if (furniturePrefab == null)
            {
                Debug.LogError($"Furniture prefab for {element.furnitureData.furnitureName} not found.");
                continue;
            }

            Vector3 spawnPosition = ConvertGridToWorldPosition(element.rootGridCoord.col, element.rootGridCoord.row);
            GameObject furnitureInstance = Instantiate(furniturePrefab, spawnPosition, GridRotationToWorld(element.rotation));
            furnitureInstance.name = element.furnitureData.furnitureName;
            if (CafeRoot != null)
            {
                furnitureInstance.transform.SetParent(CafeRoot.transform);
            }

            bool againstWall = IsAgainstWall(cafeLayout, element);
            foreach (PlacementVariants variants in furnitureInstance.GetComponentsInChildren<PlacementVariants>(true))
            {
                variants.Apply(againstWall);
            }
        }
    }

    // The layout editor turns items counterclockwise on screen, but a positive world yaw turns
    // clockwise seen from above, so the yaw is negated
    private static Quaternion GridRotationToWorld(int rotation) => Quaternion.Euler(0f, -rotation, 0f);

    // True if the furniture's back (prefab -Z) faces an outer wall. Walls sit on the edge cells, so
    // that means some footprint cell is on an edge and one step backwards from it leaves the grid.
    // Offsets are rotated like GridItem.SetRotation does, so both agree on the footprint.
    private static bool IsAgainstWall(LevelLayout layout, CafeElement element)
    {
        // Prefab back is -Z; yaw it into world space, then into grid space. Columns run toward -X
        // and rows toward +Z (see ConvertGridToWorldPosition), so col flips sign.
        Vector3 back = GridRotationToWorld(element.rotation) * Vector3.back;
        int backCol = -Mathf.RoundToInt(back.x);
        int backRow = Mathf.RoundToInt(back.z);

        int width = layout.dimensions.cols;
        int height = layout.dimensions.rows;
        bool StepLeavesGrid(int col, int row)
        {
            int c = col + backCol;
            int r = row + backRow;
            return c < 0 || c >= width || r < 0 || r >= height;
        }

        GridCoord root = element.rootGridCoord;
        if (StepLeavesGrid(root.col, root.row))
            return true;

        List<GridCoord> offsets = element.furnitureData.gridOffsets;
        if (offsets != null)
        {
            foreach (GridCoord offset in offsets)
            {
                GridCoord rotated = offset.Rotated(element.rotation);
                if (StepLeavesGrid(root.col + rotated.col, root.row + rotated.row))
                    return true;
            }
        }
        return false;
    }

    public void DestroyCafeFurniture()
    {
        if (CafeRoot == null)
            return;

        for (int i = CafeRoot.transform.childCount - 1; i >= 0; i--)
        {
            #if UNITY_EDITOR
            DestroyImmediate(CafeRoot.transform.GetChild(i).gameObject);
            #else
            Destroy(CafeRoot.transform.GetChild(i).gameObject);
            #endif
        }
    }

    private void UpdateTestLayout()
    {
        TestLayout = activePreset != null ? activePreset.ToLevelLayout() : new LevelLayout();
    }

#if UNITY_EDITOR
    private CafeLayoutPreset _subscribedPreset;

    // Debounce so a drag-scrub (which streams many intermediate values) rebuilds only once,
    // from the final settled value
    private const double RebuildDebounceSeconds = 0.1;
    private double _rebuildDueAt;
    private bool _rebuildScheduled;

    private void OnEnable()
    {
        SubscribeToPreset();
    }

    private void OnDisable()
    {
        UnsubscribeFromPreset();
        if (_rebuildScheduled)
        {
            EditorApplication.update -= DebouncedRebuild;
            _rebuildScheduled = false;
        }
    }

    // Keep the preview rebuilding whenever the active preset is edited (either in this
    // manager's inspector or directly in the Project window)
    private void SubscribeToPreset()
    {
        if (_subscribedPreset == activePreset)
            return;

        UnsubscribeFromPreset();
        if (activePreset != null)
        {
            activePreset.Changed += RebuildPreview;
            _subscribedPreset = activePreset;
        }
    }

    private void UnsubscribeFromPreset()
    {
        if (_subscribedPreset != null)
        {
            _subscribedPreset.Changed -= RebuildPreview;
            _subscribedPreset = null;
        }
    }

    // Requests a preview rebuild, debounced
    private void RebuildPreview()
    {
        _rebuildDueAt = EditorApplication.timeSinceStartup + RebuildDebounceSeconds;
        if (_rebuildScheduled)
            return;

        _rebuildScheduled = true;
        EditorApplication.update += DebouncedRebuild;
    }

    private void DebouncedRebuild()
    {
        // Wait until changes have stopped for the debounce window
        if (EditorApplication.timeSinceStartup < _rebuildDueAt)
            return;

        EditorApplication.update -= DebouncedRebuild;
        _rebuildScheduled = false;

        if (!Application.isPlaying && this != null && CafeRoot != null && TestInEditor)
        {
            UpdateTestLayout();
            // Keep the last good geometry when the layout has errors, but continue on warnings
            if (CafeLayoutValidator.HasErrors(CafeLayoutValidator.Validate(TestLayout)))
                return;

            DestroyCafeFurniture();
            PopulateCafeLevel(TestLayout);
            MarkPreviewGeometryTransient();
        }
    }

    // Flags every spawned preview instance so it is never serialized into the scene when the
    // user saves. The preview is parented under CafeRoot and regenerated on demand, so it should
    // never live in the committed scene asset. Done as a single sweep (rather than at each
    // Instantiate site) to keep the shared, runtime Populate* methods free of editor-only code.
    // The flag is per-object and doesn't propagate, so we apply it to every object in each
    // instance's hierarchy. These objects are still destroyed normally by DestroyCafeFurniture.
    private void MarkPreviewGeometryTransient()
    {
        if (CafeRoot == null)
            return;

        foreach (Transform child in CafeRoot.transform)
        {
            foreach (Transform t in child.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.hideFlags = HideFlags.DontSaveInEditor;
            }
        }
    }

    private void OnValidate()
    {
        // Re-point the Changed subscription if the active preset was swapped
        SubscribeToPreset();

        // TestInEditor was just turned off: clear the preview
        if (_prevTestInEditor && !TestInEditor && CafeRoot != null)
        {
            EditorApplication.delayCall += () =>
            {
                if (!Application.isPlaying && this != null && CafeRoot != null)
                {
                    DestroyCafeFurniture();
                }
            };
        }
        else if (TestInEditor && CafeRoot != null)
        {
            // Turned on, or any inspector change while on: rebuild
            RebuildPreview();
        }

        _prevTestInEditor = TestInEditor;
    }
#endif
}