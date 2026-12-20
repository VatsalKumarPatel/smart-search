using CoreWeb.Models;

namespace CoreWeb.Data;

// In-memory store, same shape and locking pattern as Clinical/Data/PatientStore.cs.
// Lives for the lifetime of the CoreWeb process only — no database for the POC.
public static class StaffStore
{
    private static readonly object _lock = new();
    private static int _nextId = 4;
    private static readonly List<StaffMember> _items = new()
    {
        new StaffMember { Id = 1, Name = "Dr. Rao",      Role = "Physician", Shift = "Morning" },
        new StaffMember { Id = 2, Name = "Dr. Iyer",     Role = "Physician", Shift = "Evening" },
        new StaffMember { Id = 3, Name = "Nurse Fatima", Role = "Nurse",     Shift = "Morning" },
    };

    public static List<StaffMember> All()
    {
        lock (_lock) { return _items.OrderBy(s => s.Id).ToList(); }
    }

    public static StaffMember? Get(int id)
    {
        lock (_lock) { return _items.FirstOrDefault(s => s.Id == id); }
    }

    public static StaffMember Add(string name, string role, string shift)
    {
        lock (_lock)
        {
            var s = new StaffMember { Id = _nextId++, Name = name, Role = role, Shift = shift };
            _items.Add(s);
            return s;
        }
    }

    public static StaffMember? Update(int id, string name, string role, string shift)
    {
        lock (_lock)
        {
            var s = _items.FirstOrDefault(x => x.Id == id);
            if (s != null) { s.Name = name; s.Role = role; s.Shift = shift; }
            return s;
        }
    }

    public static void Delete(int id)
    {
        lock (_lock) { _items.RemoveAll(s => s.Id == id); }
    }
}
