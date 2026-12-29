using Cardinal.WebApp.Background;
using Cardinal.WebApp.Configuration;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Email;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews(
	options => options.Filters.Add<AutoValidateAntiforgeryTokenAttribute>()
);
builder.Services.AddRouting(options => options.LowercaseUrls = true);
builder.Services.AddHttpClient();
builder.Services.AddSingleton(
	builder.Configuration.GetRequiredSection(VehicleInformationSettings.SECTION_NAME)
		.Get<VehicleInformationSettings>()!
);
builder.Services.AddSingleton<VehicleLookupQueue>();
builder.Services.AddHostedService<VehicleLookupWorker>();
builder.Services.AddScoped<IMailSender, MailKitMailSender>();
builder.Services.AddDbContext<CardinalDbContext>((services, options)
	=> options.UseSqlite(
		services.GetRequiredService<IConfiguration>().GetConnectionString("Cardinal")
	));
#if DEBUG
if (builder.Environment.IsDevelopment()) builder.Services.AddSassCompiler();
#endif

var app = builder.Build();

// An in-memory database vanishes when its last connection closes, so we hold one open while the app
// runs.
using var connection = new SqliteConnection(app.Configuration.GetConnectionString("Cardinal"));
connection.Open();
using (var scope = app.Services.CreateScope()) {
	scope.ServiceProvider.GetRequiredService<CardinalDbContext>().Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseExceptionHandler("/Home/Error");
app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
app.UseHttpsRedirection();
app.MapStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

app.Run();