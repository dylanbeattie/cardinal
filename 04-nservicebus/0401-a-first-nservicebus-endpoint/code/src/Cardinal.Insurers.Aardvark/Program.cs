using Cardinal.Insurers.Aardvark;
using Cardinal.Insurers.Common;

var builder = Host.CreateApplicationBuilder(args);
builder.AddInsurer<AardvarkInsurer>();

builder.Build().Run();