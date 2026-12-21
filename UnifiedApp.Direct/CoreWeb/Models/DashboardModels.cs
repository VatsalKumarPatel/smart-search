namespace CoreWeb.Models;

// Read-only shapes for the dashboard's non-CRUD widgets. CoreWeb never reaches into
// another module's store (Clinical/Billing/Medical) for these — each widget renders its
// own small, independent copy, same as every other cross-module boundary in this POC.
public record PatientSummary(string Name, string Status, string LastVisit);
public record AppointmentSummary(string Time, string Patient, string Clinician);
public record DepartmentOccupancy(string Department, int BedsTotal, int BedsOccupied);
public record FollowUp(string Patient, string DueDate, string Clinician);
public record Notice(string Text, string When);
public record InvoiceSummary(int Id, string Client, string Status, decimal Amount);
public record RecordSummary(string RecordId, string Patient, string Type, string RecordDate);
public record BillingStatusSummary(string Status, int Count, decimal Amount);

public class DashboardViewModel
{
    public List<PatientSummary> RecentPatients { get; set; } = new();
    public List<AppointmentSummary> TodaysAppointments { get; set; } = new();
    public List<DepartmentOccupancy> Occupancy { get; set; } = new();
    public List<FollowUp> FollowUps { get; set; } = new();
    public List<Notice> Notices { get; set; } = new();
    public List<InvoiceSummary> OutstandingInvoices { get; set; } = new();
    public List<RecordSummary> RecentRecords { get; set; } = new();
    public List<BillingStatusSummary> BillingByStatus { get; set; } = new();
    public List<StaffMember> Staff { get; set; } = new();
    public List<InventoryItem> Inventory { get; set; } = new();
}
