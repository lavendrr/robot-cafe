using System.Collections.Generic;

// Grid math for the pieces placed around the cafe's edge (walls, corners, delivery window), shared by
// CafeLayoutManager and CafeLayoutValidator. Edge prefabs follow the furniture convention (back on -Z,
// gridOffsets columns toward -X), so each one is placed with a layout-editor rotation that turns its
// back to the outside of the cafe.
public static class CafeEdges
{
    public struct DeliveryWindow
    {
        public int rotation;
        // Root cell first, then each rotated gridOffsets cell
        public List<GridCoord> cells;
        // Endcap beside the root cell; spawned mirrored
        public GridCoord nearEndcap;
        // Endcap beyond the last offset cell
        public GridCoord farEndcap;
    }

    // Rotation that turns a straight edge piece's back (-Z) outward
    public static int EdgeRotation(int col, int row, int width, int height)
    {
        if (row == 0) return 0;               // top
        if (col == width - 1) return 270;     // right
        if (row == height - 1) return 180;    // bottom
        return 90;                            // left
    }

    // A corner piece's back covers its -Z and +X sides, which face the top and left edges at rotation 0
    public static int CornerRotation(int col, int row)
    {
        bool top = row == 0;
        bool left = col == 0;
        if (top) return left ? 0 : 270;
        return left ? 90 : 180;
    }

    // Assumes the window's gridOffsets run in a straight line along +col, one cell per step
    public static DeliveryWindow GetDeliveryWindow(LevelLayout layout)
    {
        var root = new GridCoord { col = layout.deliveryTileCoords.col, row = layout.deliveryTileCoords.row };
        int rotation = EdgeRotation(root.col, root.row, layout.dimensions.cols, layout.dimensions.rows);

        var cells = new List<GridCoord> { root };
        foreach (GridCoord offset in layout.deliveryTileData.gridOffsets)
        {
            GridCoord rotated = offset.Rotated(rotation);
            cells.Add(new GridCoord { col = root.col + rotated.col, row = root.row + rotated.row });
        }

        GridCoord step = new GridCoord { col = 1 }.Rotated(rotation);
        return new DeliveryWindow
        {
            rotation = rotation,
            cells = cells,
            nearEndcap = new GridCoord { col = root.col - step.col, row = root.row - step.row },
            farEndcap = new GridCoord { col = root.col + cells.Count * step.col, row = root.row + cells.Count * step.row },
        };
    }
}
