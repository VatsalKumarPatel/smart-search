using CoreWeb.Models;

namespace CoreWeb.Data;

// Static, read-only sample data for the dashboard's non-CRUD widgets. No database for
// the POC — same in-memory approach as Clinical/Data/PatientStore.cs, just without the
// mutation methods since these eight widgets never write.
public static class DashboardSampleData
{
    public static List<PatientSummary> RecentPatients() => new()
    {
        new("Aarav Shah",  "Active",     "2026-07-10"),
        new("Priya Nair",  "Active",     "2026-07-11"),
        new("Rohan Mehta", "Discharged", "2026-07-08"),
        new("Isha Kapoor", "Active",     "2026-07-12"),
    };

    public static List<AppointmentSummary> TodaysAppointments() => new()
    {
        new("09:00", "Aarav Shah",  "Dr. Rao"),
        new("10:30", "Priya Nair",  "Dr. Iyer"),
        new("12:15", "Rohan Mehta", "Dr. Rao"),
        new("14:00", "Isha Kapoor", "Dr. Bose"),
    };

    public static List<DepartmentOccupancy> Occupancy() => new()
    {
        new("General Ward", 40, 31),
        new("ICU",           12, 11),
        new("Maternity",     18, 9),
        new("Pediatrics",    20, 14),
    };

    public static List<FollowUp> FollowUps() => new()
    {
        new("Aarav Shah",  "2026-07-18", "Dr. Rao"),
        new("Priya Nair",  "2026-07-20", "Dr. Iyer"),
        new("Rohan Mehta", "2026-07-22", "Dr. Rao"),
        new("Isha Kapoor", "2026-07-25", "Dr. Bose"),
    };

    public static List<Notice> Notices() => new()
    {
        new("Fire drill scheduled for 3 PM, main building.", "1h ago"),
        new("New intake form goes live next Monday.",         "3h ago"),
        new("MRI machine (Room 4) back online.",               "Yesterday"),
    };

    public static List<InvoiceSummary> OutstandingInvoices() => new()
    {
        new(2001, "Sunrise Clinic", "Unpaid",  4200m),
        new(2002, "Anand Wellness", "Unpaid",  1850m),
        new(2003, "Vadodara Care",  "Overdue", 3100m),
    };

    public static List<RecordSummary> RecentRecords() => new()
    {
        new("MR-9101", "Aarav Shah",  "Assessment",        "2026-07-10"),
        new("MR-9102", "Priya Nair",  "Progress note",     "2026-07-11"),
        new("MR-9103", "Rohan Mehta", "Discharge summary", "2026-07-08"),
    };

    public static List<BillingStatusSummary> BillingByStatus() => new()
    {
        new("Paid",    14, 58200m),
        new("Unpaid",   6, 12750m),
        new("Overdue",  2,  4100m),
    };
}
