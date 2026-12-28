using System;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct GridCoord
{
    public int col;
    public int row;

    // Rotates an offset in 90° steps, counterclockwise on the blueprint grid like the layout editor
    // turns items. One step maps (col, row) to (row, -col).
    public GridCoord Rotated(int rotation)
    {
        int steps = (((rotation % 360) + 360) % 360) / 90;
        GridCoord result = this;
        for (int s = 0; s < steps; s++)
        {
            result = new GridCoord { col = result.row, row = -result.col };
        }
        return result;
    }
}

[CreateAssetMenu(fileName = "FD_New", menuName = "Furniture Data")]
public class FurnitureData : ScriptableObject
{
    public string furnitureName;
    public GameObject prefab;
    public int cost;
    public List<GridCoord> gridOffsets;
    public Sprite catalogSprite;
    public List<Sprite> gridSprites;
    public string tooltipText;
    public Boolean isSellable;
    public List<FurnitureArea> validAreas;

    [Header("Icon Baking")]
    [Tooltip("Generate gridSprites with Robot Cafe > Bake All Furniture Icons")]
    public bool bakeGridIcon = true;
    [Tooltip("Generate catalogSprite with Robot Cafe > Bake All Furniture Icons")]
    public bool bakeCatalogIcon = true;
}
