using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cardinal.FailureSimulator;

public static class FailureSimulationExtensions {
	/// <summary>
	/// Adds failure simulation, with settings from the "FailureSimulation" configuration section.
	/// Invalid settings stop the service from starting.
	/// </summary>
	public static IServiceCollection AddFailureSimulation(this IServiceCollection services, IConfiguration configuration) {
		var settings = configuration.GetSection(FailureSettings.SECTION_NAME).Get<FailureSettings>() ?? new();
		var errors = settings.Validate();
		if (errors.Count > 0) {
			var problems = errors.Select(error => $"{error.Key}: {String.Join(" ", error.Value)}");
			throw new InvalidOperationException($"Invalid {FailureSettings.SECTION_NAME} settings. {String.Join(" ", problems)}");
		}

		services.AddSingleton(new FailureSettingsStore(settings));
		services.TryAddSingleton<IGenerateRandomNumbers, Randomizer>();
		services.TryAddSingleton<IFailureResponses, ProblemDetailsFailureResponses>();
		services.TryAddSingleton(TimeProvider.System);
		return services;
	}

	/// <summary>
	/// Makes endpoints marked with <see cref="SimulateFailuresAttribute"/> or
	/// <see cref="WithFailureSimulation{TBuilder}"/> misbehave.
	/// </summary>
	public static IApplicationBuilder UseFailureSimulation(this IApplicationBuilder app)
		=> app.UseMiddleware<FailureSimulationMiddleware>();

	/// <summary>Lets this endpoint, or every endpoint in this group, misbehave.</summary>
	public static TBuilder WithFailureSimulation<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
		=> builder.WithMetadata(new SimulateFailuresAttribute());
}
