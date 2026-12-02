using CoreWeb.Models;

namespace CoreWeb.Data;

public static class InventoryStore
{
    private static readonly object _lock = new();
    private static int _nextId = 4;
    private static readonly List<InventoryItem> _items = new()
    {
        new InventoryItem { Id = 1, Name = "Surgical Gloves (box)", Quantity = 42, ReorderLevel = 20 },
        new InventoryItem { Id = 2, Name = "IV Fluid Bags",         Quantity = 8,  ReorderLevel = 15 },
        new InventoryItem { Id = 3, Name = "Face Masks (box)",      Quantity = 65, ReorderLevel = 30 },
    };

    public static List<InventoryItem> All()
    {
        lock (_lock) { return _items.OrderBy(i => i.Id).ToList(); }
    }

    public static InventoryItem? Get(int id)
    {
        lock (_lock) { return _items.FirstOrDefault(i => i.Id == id); }
    }

    public static InventoryItem Add(string name, int quantity, int reorderLevel)
    {
        lock (_lock)
        {
            var i = new InventoryItem { Id = _nextId++, Name = name, Quantity = quantity, ReorderLevel = reorderLevel };
            _items.Add(i);
            return i;
        }
    }

    public static InventoryItem? Update(int id, string name, int quantity, int reorderLevel)
    {
        lock (_lock)
        {
            var i = _items.FirstOrDefault(x => x.Id == id);
            if (i != null) { i.Name = name; i.Quantity = quantity; i.ReorderLevel = reorderLevel; }
            return i;
        }
    }

    public static void Delete(int id)
    {
        lock (_lock) { _items.RemoveAll(i => i.Id == id); }
    }
}
