namespace Legacy.Data;

public class Order
{
    public int Id { get; set; }
    public string Patient { get; set; } = "";
    public string Item { get; set; } = "";
    public int Quantity { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime OrderedOn { get; set; }
}

// In-memory, like the rest of the POC.
public static class OrderStore
{
    public static readonly string[] Statuses = { "Pending", "Dispatched", "Delivered", "Cancelled" };

    private static readonly object Gate = new();
    private static readonly List<Order> Orders = new()
    {
        new() { Id = 1001, Patient = "Asha Verma",   Item = "Wheelchair (standard)",  Quantity = 1, Status = "Delivered",  OrderedOn = DateTime.Today.AddDays(-9) },
        new() { Id = 1002, Patient = "Rohan Mehta",  Item = "Insulin pen needles",    Quantity = 4, Status = "Dispatched", OrderedOn = DateTime.Today.AddDays(-3) },
        new() { Id = 1003, Patient = "Priya Nair",   Item = "Blood glucose strips",   Quantity = 2, Status = "Pending",    OrderedOn = DateTime.Today.AddDays(-1) },
        new() { Id = 1004, Patient = "Imran Shaikh", Item = "Nebulizer kit",          Quantity = 1, Status = "Pending",    OrderedOn = DateTime.Today },
        new() { Id = 1005, Patient = "Meera Iyer",   Item = "Compression stockings",  Quantity = 2, Status = "Cancelled",  OrderedOn = DateTime.Today.AddDays(-14) },
    };

    public static List<Order> All() { lock (Gate) return Orders.OrderByDescending(o => o.Id).ToList(); }
    public static Order? Get(int id) { lock (Gate) return Orders.FirstOrDefault(o => o.Id == id); }

    public static Order? Update(int id, int quantity, string status)
    {
        lock (Gate)
        {
            var o = Orders.FirstOrDefault(x => x.Id == id);
            if (o is null) return null;
            o.Quantity = quantity;
            o.Status = status;
            return o;
        }
    }
}
