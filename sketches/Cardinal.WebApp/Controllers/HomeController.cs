using System.Diagnostics;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Controllers;

public class HomeController : Controller {
	public IActionResult Index() => View();

	public IActionResult Privacy() => View();

	[ResponseCache(NoStore = true)]
	public IActionResult Error(int statusCode = 500)
		=> View(new ErrorViewModel(statusCode, Activity.Current?.Id ?? HttpContext.TraceIdentifier));
}