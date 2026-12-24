using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.Plumbing;

public static class PlumbingExtensions {
	public static IServiceCollection AddMessaging(this IServiceCollection services)
		=> services
			.AddSingleton<PlumbingMetrics>()
			.AddSingleton<RabbitMqConnection>()
			.AddSingleton<RabbitMqMessageBus>()
			.AddSingleton<IMessageBus>(provider => provider.GetRequiredService<RabbitMqMessageBus>());

	/// <summary>Starts receiving one type of message, and gives each one to this handler.</summary>
	public static IServiceCollection AddMessageHandler<TMessage, THandler>(
		this IServiceCollection services
	)
		where THandler : class, IMessageHandler<TMessage>
		=> services
			.AddScoped<IMessageHandler<TMessage>, THandler>()
			.AddHostedService<MessageConsumer<TMessage>>();
}
