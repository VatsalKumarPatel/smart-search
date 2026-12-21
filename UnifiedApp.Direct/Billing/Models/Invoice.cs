namespace Billing.Models;

public class Invoice
{
    public int Id { get; set; }
    public string Client { get; set; } = "";
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Unpaid";   // Paid / Unpaid
}
