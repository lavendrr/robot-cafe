using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// TODO - change the color thing from colliders to cursor hover to avoid overlapping cell issue

public enum FurnitureArea
{
    kitchen, dining
}

public class PlanningManager : MonoBehaviour
{
    public static PlanningManager Instance { get; private set; }

    [SerializeField]
    private GameObject gridObj, catalogGridContent, tooltipPanel, cellPrefab, catalogIconPrefab, gridItemPrefab;
    public GameObject[,] gridArray;
    [SerializeField]
    public List<FurnitureData> testFurniture;

    public GridItem currentItem = null;
    [SerializeField]
    PlanningUI planningUI;
    [SerializeField]
    LayoutEditorUI layoutEditorUI;

    public GridSlot hoverCell;
    public int numDiningTiles = 0;
    public event Action OnLayoutChanged;

    // Start is called before the first frame update
    void Start()
    {
        // If there is an instance, and it's not me, delete myself.
        if (Instance != null && Instance != this)
        {
            Destroy(this);
        }
        else
        {
            Instance = this;
        }

        CreateBlueprintGrid();
        PopulateCatalogPanel();
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void CreateBlueprintGrid()
    {
        LevelLayout layout = SaveManager.Instance.GetCafeLayout();
        if (layout == null)
        {
            Debug.LogError("LevelLayout retrieved from SaveManager was null.");
            return;
        }
        int rows = layout.dimensions.rows;
        int cols = layout.dimensions.cols;

        gridObj.GetComponent<GridLayoutGroup>().constraintCount = rows;

        gridArray = new GameObject[rows, cols];

        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < cols; col++)
            {
                // Create an instance of the prefab and child it to the gridRoot
                GameObject clone = Instantiate(cellPrefab, gridObj.transform);
                clone.GetComponent<GridSlot>().SetCoords((row, col));
                // Add names to the cells to help differentiate the generated objects
                clone.name = string.Format("Cell {0}, {1}", row, col);
                // Save it to the corresponding spot in the array
                gridArray[row, col] = clone;
            }
        }

        PlaceDeliveryWindow(layout);
        LoadFurnitureIntoGrid(layout);
    }

    // Reserves the delivery window's cells and shows its grid sprites, placed and rotated the way the
    // shift spawns it (see CafeLayoutManager.PopulateWalls)
    private void PlaceDeliveryWindow(LevelLayout layout)
    {
        if (layout.deliveryTileData == null)
            return;

        CafeEdges.DeliveryWindow window = CafeEdges.GetDeliveryWindow(layout);
        List<GridSlot> cells = window.cells.ConvertAll(cell => gridArray[cell.row, cell.col].GetComponent<GridSlot>());
        GridSlot.OccupyCells(cells, layout.deliveryTileData.gridSprites, window.rotation);
    }

    public void LoadFurnitureIntoGrid(LevelLayout layout)
    {
        LoadElements(layout.elements);
    }

    private void LoadElements(List<CafeElement> elements)
    {
        int rows = gridArray.GetLength(0);
        int cols = gridArray.GetLength(1);
        foreach (var element in elements)
        {
            int row = element.rootGridCoord.row;
            int col = element.rootGridCoord.col;
            if (row >= 0 && row < rows && col >= 0 && col < cols)
            {
                var cell = gridArray[row, col];
                GameObject spawnedItem = Instantiate(gridItemPrefab, gridObj.transform);
                spawnedItem.GetComponent<Image>().sprite = element.furnitureData.catalogSprite;
                GridItem gridItem = spawnedItem.GetComponent<GridItem>();
                gridItem.Init(element.furnitureData);
                gridItem.SetRotation(element.rotation);
                gridItem.image.sprite = element.furnitureData.gridSprites[0];
                if (!cell.GetComponent<GridSlot>().AttemptItemSlot(spawnedItem, element.rotation))
                {
                    Debug.LogError("Failed to slot " + element.furnitureData.furnitureName + " into cell at (" + row + ", " + col + ")");
                    Destroy(spawnedItem);
                }
            }
        }
    }

    private void ClearPlacedFurniture()
    {
        foreach (GridItem item in gridObj.GetComponentsInChildren<GridItem>())
        {
            Transform parent = item.transform.parent;
            if (parent != null && parent.TryGetComponent<GridSlot>(out var slot))
                slot.OnRemove(item);

            item.transform.SetParent(null);
            Destroy(item.gameObject);
        }
    }

    public void RevertLayout(List<CafeElement> elements)
    {
        if (gridArray == null)
            return;

        ClearPlacedFurniture();
        LoadElements(elements);

        OnLayoutChanged?.Invoke();
    }

    private void PopulateCatalogPanel()
    {
        Dictionary<FurnitureData, int> catalogFurniture = new Dictionary<FurnitureData, int>();//SaveManager.Instance.GetCatalogList();
        // For each furniture object in the test list, add a value of 5 to the dictionary
        foreach (FurnitureData f in testFurniture)
        {
            catalogFurniture.Add(f, f.cost);
        }
        foreach (KeyValuePair<FurnitureData, int> element in catalogFurniture)
        {
            // Spawn a CatalogItem prefab under the catalog grid Content object
            GameObject item = Instantiate(catalogIconPrefab, catalogGridContent.transform);
            // Initialize the CatalogItem with the furniture icon and name
            item.GetComponent<GridItemSpawner>().furnitureType = element.Key;
            item.GetComponent<GridItemSpawner>().gridItemPrefab = gridItemPrefab;
            item.GetComponent<Image>().sprite = element.Key.catalogSprite;
            item.transform.Find("NumberPip").GetComponentInChildren<TextMeshProUGUI>().text = element.Value.ToString() + "c";
            item.transform.Find("ItemName").GetComponent<TextMeshProUGUI>().text = element.Key.furnitureName;
        }
    }

    public void ShowTooltip(FurnitureData furnitureData)
    {
        tooltipPanel.SetActive(true);
        tooltipPanel.transform.Find("ToolTipTitle").GetComponent<TextMeshProUGUI>().text = furnitureData.furnitureName;
        tooltipPanel.transform.Find("ToolTipText").GetComponent<TextMeshProUGUI>().text = ParseText(furnitureData.tooltipText);
        LayoutRebuilder.ForceRebuildLayoutImmediate(tooltipPanel.GetComponent<RectTransform>());
    }

    public void HideTooltip()
    {
        tooltipPanel.SetActive(false);
    }

    public string ParseText(string input)
    {
        return input.Replace("\\n", "\n");
    }

    public List<CafeElement> GetFinalGrid()
    {
        List<CafeElement> output = new();

        foreach (GameObject cell in gridArray)
        {
            if (cell.GetComponent<GridSlot>().GetOccupiedStatus())
            {
                if (cell.GetComponentInChildren<GridItem>() == null)
                {
                    continue; // This is just an offset cell, not a root cell
                }
                var coords = cell.GetComponent<GridSlot>().GetCoords();
                output.Add(new CafeElement
                {
                    furnitureData = cell.GetComponentInChildren<GridItem>().furnitureData,
                    rootGridCoord = new GridCoord { col = coords.Item2, row = coords.Item1 },
                    rotation = cell.GetComponentInChildren<GridItem>().rotation
                });
            }
        }
        return output;
    }

    public void SetCurrentItem(GridItem item)
    {
        currentItem = item;
    }

    void OnRotateRight()
    {
        if (currentItem != null)
        {
            currentItem.RotateClockwise();
        }
    }

    void OnRotateLeft()
    {
        if (currentItem != null)
        {
            currentItem.RotateCounterclockwise();
        }
    }

    void OnToggleAreaType()
    {
        if (hoverCell is not null && currentItem == null)
        {
            hoverCell.ToggleAreaType();
        }
    }

    public void NotifyLayoutChanged()
    {
        OnLayoutChanged?.Invoke();
    }

    public int GetUnsavedFurnitureCost()
    {
        if (gridArray == null)
            return 0;

        Dictionary<FurnitureData, int> savedCounts = CountByFurniture(SaveManager.Instance.GetCafeLayout()?.elements);
        Dictionary<FurnitureData, int> currentCounts = CountByFurniture(GetFinalGrid());

        int cost = 0;
        foreach (var entry in currentCounts)
        {
            int savedCount = savedCounts.TryGetValue(entry.Key, out int c) ? c : 0;
            int added = entry.Value - savedCount;
            if (added > 0)
                cost += added * entry.Key.cost;
        }
        return cost;
    }

    private static Dictionary<FurnitureData, int> CountByFurniture(List<CafeElement> elements)
    {
        Dictionary<FurnitureData, int> counts = new();
        if (elements == null)
            return counts;

        foreach (CafeElement element in elements)
        {
            if (element.furnitureData == null)
                continue;
            counts.TryGetValue(element.furnitureData, out int c);
            counts[element.furnitureData] = c + 1;
        }
        return counts;
    }
}
