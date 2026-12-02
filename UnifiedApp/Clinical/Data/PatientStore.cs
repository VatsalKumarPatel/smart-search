using Clinical.Models;

namespace Clinical.Data;

// Simple in-memory store. Lives for the lifetime of the Clinical process.
// No database needed for the POC.
public static class PatientStore
{
    private static readonly object _lock = new();
    private static int _nextId = 4;
    private static readonly List<Patient> _items = new()
    {
        new Patient { Id = 1, Name = "Aarav Shah",  Status = "Active" },
        new Patient { Id = 2, Name = "Priya Nair",  Status = "Active" },
        new Patient { Id = 3, Name = "Rohan Mehta", Status = "Discharged" },
    };

    public static List<Patient> All()
    {
        lock (_lock) { return _items.OrderBy(p => p.Id).ToList(); }
    }

    public static Patient? Get(int id)
    {
        lock (_lock) { return _items.FirstOrDefault(p => p.Id == id); }
    }

    public static Patient Add(string name, string status)
    {
        lock (_lock)
        {
            var p = new Patient { Id = _nextId++, Name = name, Status = status };
            _items.Add(p);
            return p;
        }
    }

    public static Patient? Update(int id, string name, string status)
    {
        lock (_lock)
        {
            var p = _items.FirstOrDefault(x => x.Id == id);
            if (p != null) { p.Name = name; p.Status = status; }
            return p;
        }
    }

    public static void Delete(int id)
    {
        lock (_lock) { _items.RemoveAll(p => p.Id == id); }
    }
}
