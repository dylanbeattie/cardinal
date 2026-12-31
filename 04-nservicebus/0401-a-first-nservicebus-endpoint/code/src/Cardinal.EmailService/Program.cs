using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();

var endpoint = new EndpointConfiguration("Cardinal.EmailService");
endpoint.UseTransport(new RabbitMQTransport(
	RoutingTopology.Conventional(QueueType.Quorum),
	builder.Configuration.GetConnectionString("rabbitmq")!
) {
	ManagementApiConfiguration = new(builder.Configuration["RabbitMq:ManagementUrl"]!)
});
endpoint.UseSerialization<SystemJsonSerializer>();
endpoint.EnableInstallers();
builder.Services.AddNServiceBusEndpoint(endpoint);

builder.Build().Run();