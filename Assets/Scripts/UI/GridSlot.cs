using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Linq;

public class GridSlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField]
    private bool occupied = false;
    [SerializeField]
    private Image image;
    private (int, int) coords;
    // Every cell of the item occupying this one (shared by all of them), or null when unoccupied
    private List<GridSlot> occupiedGroup;
    // Cells recolored by this cell's last HoverColor, so DisableHoverColor restores exactly those
    private readonly List<GridSlot> hoverHighlighted = new();
    public FurnitureArea areaType { get; private set; } = FurnitureArea.kitchen;

    void Start()
    {
        if (image == null)
        {
            image = GetComponent<Image>();
        }
    }

    public void SetCoords((int, int) coords)
    {
        this.coords = coords;
    }

    public (int, int) GetCoords()
    {
        return coords;
    }

    public void HighlightSquare()
    {

    }

    // Returns true if item was successfully slotted in
    public bool AttemptItemSlot(GameObject dropped, int rotation = 0)
    {
        GridItem gridItem = dropped.GetComponent<GridItem>();
        if (gridItem == null)
            return false;

        // Fails if the item would leave the grid or any of its cells already has something slotted in
        List<GridSlot> cells = GetFootprint(gridItem.GetOffsets(), out bool fits);
        if (!fits || cells.Exists(cell => cell.GetOccupiedStatus(gridItem.furnitureData.validAreas)))
            return false;

        OccupyCells(cells, gridItem.furnitureData.gridSprites, rotation);

        // Reparent the item and reset the previous parent
        dropped.transform.SetParent(transform);
        gridItem.previousParent = transform.root;
        return true;
    }

    // Occupies cells together as one item: cells[i] shows sprites[i] (root first, then each offset), and
    // they're removed and hover-highlighted as a group
    public static void OccupyCells(List<GridSlot> cells, List<Sprite> sprites, int rotation)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            Sprite sprite = sprites != null && i < sprites.Count ? sprites[i] : null;
            cells[i].SetOccupiedStatus(true, sprite, rotation);
            cells[i].occupiedGroup = cells;
        }
    }

    // This cell followed by the cell at each offset from it. fits is false if any offset leaves the grid;
    // those offsets are left out.
    private List<GridSlot> GetFootprint(List<GridCoord> offsets, out bool fits)
    {
        GameObject[,] grid = PlanningManager.Instance.gridArray;
        var cells = new List<GridSlot> { this };
        fits = true;
        if (offsets == null)
            return cells;

        foreach (GridCoord offset in offsets)
        {
            int row = coords.Item1 + offset.row;
            int col = coords.Item2 + offset.col;
            if (row < 0 || row >= grid.GetLength(0) || col < 0 || col >= grid.GetLength(1))
            {
                fits = false;
                continue;
            }
            cells.Add(grid[row, col].GetComponent<GridSlot>());
        }
        return cells;
    }

    public bool GetOccupiedStatus(List<FurnitureArea> validAreas = null)
    {
        // Return the actual occupied status if passed null or if the source area type matches, otherwise always return occupied (incompatible)
        if (validAreas is null || validAreas.Contains(areaType)) return occupied;
        return true;    
    }

    // Set occupied/unoccupied and optionally update sprite for this slot
    public void SetOccupiedStatus(bool occ, Sprite sprite = null, int rotation = 0)
    {
        // This method gets called from PlanningManager on Start, which may run before GridSlot's Start,
        // so we need to make sure image is assigned
        if (image == null)
        {
            image = GetComponent<Image>();
        }

        if (occ)
        {
            // Occupied cells are shown by their sprite alone, so they keep the plain white tint
            image.color = Color.white;
            image.sprite = sprite;
            // apply rotation to the image rect transform
            image.rectTransform.localEulerAngles = new Vector3(0f, 0f, rotation);
        }
        else
        {
            image.color = Color.white;
            // clear the sprite when unoccupied
            image.sprite = null;
            image.rectTransform.localEulerAngles = Vector3.zero;
            occupiedGroup = null;
        }

        occupied = occ;
    }

    // Called when an item is removed from a slot. Frees every cell the item occupied, as recorded when it
    // was slotted, so it doesn't matter if the item has been rotated since.
    public void OnRemove(GridItem item)
    {
        List<GridSlot> cells = occupiedGroup ?? new List<GridSlot> { this };
        foreach (GridSlot cell in cells)
        {
            cell.SetOccupiedStatus(false);
        }
    }

    // Colors the cells the item would cover green, or red where it's blocked. A blocking item is
    // highlighted red across all its cells, not just the ones overlapped.
    public void HoverColor(GridItem item)
    {
        DisableHoverColor(item);

        List<GridSlot> footprint = GetFootprint(item.GetOffsets(), out bool fits);
        foreach (GridSlot cell in footprint)
        {
            bool blocked = !fits || cell.GetOccupiedStatus(item.furnitureData.validAreas);
            Highlight(cell, blocked ? Color.red : Color.green);
        }
        foreach (GridSlot cell in footprint)
        {
            if (cell.occupiedGroup == null)
                continue;
            foreach (GridSlot occupantCell in cell.occupiedGroup)
            {
                Highlight(occupantCell, Color.red);
            }
        }
    }

    public void DisableHoverColor(GridItem item)
    {
        foreach (GridSlot cell in hoverHighlighted)
        {
            cell.SetTint(cell.RestingColor());
        }
        hoverHighlighted.Clear();
    }

    private void Highlight(GridSlot cell, Color color)
    {
        cell.SetTint(color);
        if (!hoverHighlighted.Contains(cell))
            hoverHighlighted.Add(cell);
    }

    // A root cell's GridItem draws its own image on top of the cell, so it's tinted along with it
    private void SetTint(Color color)
    {
        image.color = color;
        GridItem item = GetComponentInChildren<GridItem>();
        if (item != null)
            item.image.color = color;
    }

    // Color a cell returns to after a hover: yellow if empty and dining, otherwise white (occupied cells show their sprite)
    private Color RestingColor()
    {
        return !GetOccupiedStatus() && areaType == FurnitureArea.dining ? Color.yellow : Color.white;
    }

    public void ToggleAreaType()
    {
        if (!GetOccupiedStatus())
        {
            if (areaType == FurnitureArea.kitchen)
            {
                if (CheckDiningAreaContinuity())
                {
                    areaType = FurnitureArea.dining;
                    PlanningManager.Instance.numDiningTiles += 1;
                }
            }
            else
            {
                areaType = FurnitureArea.kitchen;
                PlanningManager.Instance.numDiningTiles -= 1;
            }
            Debug.Log($"Cell {coords} is now {(areaType == FurnitureArea.kitchen ? "kitchen" : "dining")}");
        }
        else
        {
            Debug.Log("Tile is occupied, can't change tile type");
        }
        
        image.color = areaType == FurnitureArea.dining ? Color.yellow : Color.white;
    }

    private bool CheckDiningAreaContinuity()
    {
        if (PlanningManager.Instance.numDiningTiles == 0)
        {
            Debug.Log("Initial dining tile placed");
            return true;
        }
        
        GridSlot[] slotsToCheck = new GridSlot[4];
        slotsToCheck = slotsToCheck.Select((slot, index) =>
        {
            try
            {
                switch (index)
                {
                    case 0:
                        return PlanningManager.Instance.gridArray[coords.Item1 - 1, coords.Item2].GetComponent<GridSlot>();
                    case 1:
                        return PlanningManager.Instance.gridArray[coords.Item1, coords.Item2 + 1].GetComponent<GridSlot>();
                    case 2:
                        return PlanningManager.Instance.gridArray[coords.Item1 + 1, coords.Item2].GetComponent<GridSlot>();
                    case 3:
                        return PlanningManager.Instance.gridArray[coords.Item1, coords.Item2 - 1].GetComponent<GridSlot>();
                }
            }
            catch (IndexOutOfRangeException)
            {
                return null;
            }
            return null;
        }).ToArray();

        foreach (GridSlot slot in slotsToCheck)
        {
            if (slot != null && slot.areaType == FurnitureArea.dining)
            {
                Debug.Log($"Slot {slot.coords.Item1}, {slot.coords.Item2} is valid, passing continuity check");
                return true;
            }
        }
        return false;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        PlanningManager.Instance.hoverCell = this;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        PlanningManager.Instance.hoverCell = null;
    }
}
