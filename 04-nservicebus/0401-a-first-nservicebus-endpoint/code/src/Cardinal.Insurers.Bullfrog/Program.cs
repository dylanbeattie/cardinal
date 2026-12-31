using Cardinal.Insurers.Bullfrog;
using Cardinal.Insurers.Common;

var builder = Host.CreateApplicationBuilder(args);
builder.AddInsurer<BullfrogInsurer>();

builder.Build().Run();