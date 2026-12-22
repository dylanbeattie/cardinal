using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Controllers;

public class ElementsController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
