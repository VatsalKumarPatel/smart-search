using Microsoft.AspNetCore.Mvc;
using CoreWeb.Data;
using CoreWeb.Models;

namespace CoreWeb.Controllers;

public class DashboardController : Controller
{
    // GET /dashboard — the 10-widget overview screen
    public IActionResult Index()
    {
        var vm = new DashboardViewModel
        {
            RecentPatients = DashboardSampleData.RecentPatients(),
            TodaysAppointments = DashboardSampleData.TodaysAppointments(),
            Occupancy = DashboardSampleData.Occupancy(),
            FollowUps = DashboardSampleData.FollowUps(),
            Notices = DashboardSampleData.Notices(),
            OutstandingInvoices = DashboardSampleData.OutstandingInvoices(),
            RecentRecords = DashboardSampleData.RecentRecords(),
            BillingByStatus = DashboardSampleData.BillingByStatus(),
            Staff = StaffStore.All(),
            Inventory = InventoryStore.All(),
        };
        return View(vm);
    }

    // ----- Staff On Duty: CRUD (same pattern as Clinical's Patients) -----
    [HttpPost]
    public IActionResult CreateStaff(string name, string role, string shift)
    {
        if (string.IsNullOrWhiteSpace(name)) return BadRequest();
        var s = StaffStore.Add(name.Trim(), string.IsNullOrWhiteSpace(role) ? "Nurse" : role,
            string.IsNullOrWhiteSpace(shift) ? "Morning" : shift);
        return PartialView("_StaffRow", s);
    }

    [HttpGet]
    public IActionResult EditStaff(int id)
    {
        var s = StaffStore.Get(id);
        return s is null ? NotFound() : PartialView("_StaffEditRow", s);
    }

    [HttpGet]
    public IActionResult StaffRow(int id)   // used by "Cancel"
    {
        var s = StaffStore.Get(id);
        return s is null ? NotFound() : PartialView("_StaffRow", s);
    }

    [HttpPost]
    public IActionResult UpdateStaff(int id, string name, string role, string shift)
    {
        var s = StaffStore.Update(id, (name ?? "").Trim(), role ?? "Nurse", shift ?? "Morning");
        return s is null ? NotFound() : PartialView("_StaffRow", s);
    }

    [HttpDelete]
    public IActionResult DeleteStaff(int id)
    {
        StaffStore.Delete(id);
        return Content("");
    }

    // ----- Inventory / Supplies: CRUD -----
    [HttpPost]
    public IActionResult CreateInventoryItem(string name, int quantity, int reorderLevel)
    {
        if (string.IsNullOrWhiteSpace(name)) return BadRequest();
        var i = InventoryStore.Add(name.Trim(), quantity, reorderLevel);
        return PartialView("_InventoryRow", i);
    }

    [HttpGet]
    public IActionResult EditInventoryItem(int id)
    {
        var i = InventoryStore.Get(id);
        return i is null ? NotFound() : PartialView("_InventoryEditRow", i);
    }

    [HttpGet]
    public IActionResult InventoryRow(int id)   // used by "Cancel"
    {
        var i = InventoryStore.Get(id);
        return i is null ? NotFound() : PartialView("_InventoryRow", i);
    }

    [HttpPost]
    public IActionResult UpdateInventoryItem(int id, string name, int quantity, int reorderLevel)
    {
        var i = InventoryStore.Update(id, (name ?? "").Trim(), quantity, reorderLevel);
        return i is null ? NotFound() : PartialView("_InventoryRow", i);
    }

    [HttpDelete]
    public IActionResult DeleteInventoryItem(int id)
    {
        InventoryStore.Delete(id);
        return Content("");
    }
}
