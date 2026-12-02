using Billing.Models;

namespace Billing.Data;

public static class InvoiceStore
{
    private static readonly List<Invoice> _items = new()
    {
        new Invoice { Id = 1001, Client = "Sunrise Clinic",  Amount = 4200m, Status = "Paid" },
        new Invoice { Id = 1002, Client = "Anand Wellness",  Amount = 1850m, Status = "Unpaid" },
        new Invoice { Id = 1003, Client = "Vadodara Care",   Amount = 3100m, Status = "Unpaid" },
        new Invoice { Id = 1004, Client = "Harmony Center",  Amount = 990m,  Status = "Paid" },
    };

    public static List<Invoice> All() => _items.OrderBy(i => i.Id).ToList();
}
