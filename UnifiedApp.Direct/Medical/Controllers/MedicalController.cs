using Microsoft.AspNetCore.Mvc;

namespace Medical.Controllers;

public class MedicalController : Controller
{
    public IActionResult Index()   => View();
    public IActionResult Records() => View();
}
