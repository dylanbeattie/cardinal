using Cardinal.Insurers.Capybara;
using Cardinal.Insurers.Common;

var builder = Host.CreateApplicationBuilder(args);
builder.AddInsurer<CapybaraInsurer>();

builder.Build().Run();