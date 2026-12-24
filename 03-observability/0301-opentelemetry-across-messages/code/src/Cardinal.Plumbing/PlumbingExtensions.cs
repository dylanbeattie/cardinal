using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.Plumbing;

public static class PlumbingExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddMessaging()
			=> services
				.AddSingleton<PlumbingMetrics>()
				.AddSingleton<RabbitMqConnection>()
				.AddSingleton<RabbitMqMessageBus>()
				.AddSingleton<IMessageBus>(provider =>
					provider.GetRequiredService<RabbitMqMessageBus>());

		/// <summary>Starts receiving one type of message, and gives each one to this handler.</summary>
		public IServiceCollection AddMessageHandler<TMessage, THandler>()
			where THandler : class, IMessageHandler<TMessage>
			=> services
				.AddScoped<IMessageHandler<TMessage>, THandler>()
				.AddHostedService<MessageConsumer<TMessage>>();
	}
}
