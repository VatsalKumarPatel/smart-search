using Microsoft.AspNetCore.Mvc;
using Clinical.Data;

namespace Clinical.Controllers;

public class ClinicalController : Controller
{
    // ----- pages -----
    public IActionResult Index()        => View();
    public IActionResult Appointments() => View();
    public IActionResult Patients()     => View(PatientStore.All());

    // ----- CRUD endpoints (return small HTML fragments for htmx) -----
    [HttpPost]
    public IActionResult CreatePatient(string name, string status)
    {
        if (string.IsNullOrWhiteSpace(name)) return BadRequest();
        var p = PatientStore.Add(name.Trim(), string.IsNullOrWhiteSpace(status) ? "Active" : status);
        return PartialView("_PatientRow", p);
    }

    [HttpGet]
    public IActionResult EditPatient(int id)
    {
        var p = PatientStore.Get(id);
        return p is null ? NotFound() : PartialView("_PatientEditRow", p);
    }

    [HttpGet]
    public IActionResult PatientRow(int id)   // used by "Cancel"
    {
        var p = PatientStore.Get(id);
        return p is null ? NotFound() : PartialView("_PatientRow", p);
    }

    [HttpPost]
    public IActionResult UpdatePatient(int id, string name, string status)
    {
        var p = PatientStore.Update(id, (name ?? "").Trim(), status ?? "Active");
        return p is null ? NotFound() : PartialView("_PatientRow", p);
    }

    [HttpDelete]
    public IActionResult DeletePatient(int id)
    {
        PatientStore.Delete(id);
        return Content("");   // empty body -> the row is removed by the outerHTML swap
    }
}
