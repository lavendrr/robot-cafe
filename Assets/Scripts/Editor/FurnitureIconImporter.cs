using UnityEditor;

// Forces sprite import settings on everything FurnitureIconBaker writes, so the generated PNGs
// come in correctly on first import and on fresh clones without per-file setup.
public class FurnitureIconImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(FurnitureIconBaker.CatalogFolder + "/") &&
            !assetPath.StartsWith(FurnitureIconBaker.GridFolder + "/"))
            return;

        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
    }
}
