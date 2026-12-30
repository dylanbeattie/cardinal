using System.Net.Http.Json;
using System.Text.Json;
using Cardinal.Insurers.Common;
using Cardinal.Messages;

namespace Cardinal.Insurers.Capybara;

/// <summary>JSON in snake_case, OAuth, months and pence.</summary>
public class CapybaraInsurer(IHttpClientFactory http, IConfiguration configuration) : IInsurer {
	private record TokenReply(string AccessToken);
	private record Reply<T>(T Data);
	private record Quotation(string Id, Money? Premium, Money? Excess, Decline? Decline);
	private record Money(long AmountMinor);
	private record Decline(string Message);
	private record Policy(string PolicyId);

	private static readonly JsonSerializerOptions snakeCase = new(JsonSerializerDefaults.Web) {
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
	};

	public string Name => "Capybara";

	public async Task<InsurerQuote> GetQuoteAsync(QuoteRequested request, CancellationToken cancel) {
		using var client = http.CreateClient();
		var token = await GetTokenAsync(client, cancel);
		var url = $"{configuration["Capybara:Url"]}/v2/quotations";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", token) },
			Content = JsonContent.Create(new {
				Policyholder = new {
					request.Driver.Title,
					GivenName = request.Driver.FirstName,
					FamilyName = request.Driver.LastName,
					BirthDate = request.Driver.DateOfBirth,
					LicenceKind = request.Driver.LicenceType switch {
						LicenceType.FullUk => "uk_full",
						LicenceType.FullUkAutomatic => "uk_full_automatic",
						LicenceType.ProvisionalUk => "uk_provisional",
						LicenceType.FullEu => "eu_full",
						LicenceType.FullEuropean => "european_full",
						_ => "international_full"
					},
					LicenceHeldMonths = request.Driver.LicenceYears * 12,
					request.Cover.NoClaimsYears
				},
				Vehicle = new {
					RegistrationMark = request.Car.Registration,
					request.Car.Make,
					request.Car.Model,
					request.Car.YearOfManufacture,
					EngineCapacityCc = request.Car.EngineSizeInCc ?? 0,
					Fuel = request.Car.FuelType switch {
						FuelType.Petrol => "petrol",
						FuelType.Diesel => "diesel",
						FuelType.Electric => "electric",
						FuelType.Hybrid => "hybrid",
						_ => "other"
					},
					ValueMinor = request.Car.Value * 100
				},
				Cover = new {
					Level = request.Cover.CoverType switch {
						CoverType.Comprehensive => 1,
						CoverType.ThirdPartyFireAndTheft => 2,
						_ => 3
					},
					StartsAt = request.Cover.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
				}
			}, options: snakeCase)
		}, cancel);
		response.EnsureSuccessStatusCode();
		var reply = await response.Content.ReadFromJsonAsync<Reply<Quotation>>(snakeCase, cancel);
		var quotation = reply!.Data;

		return new(
			quotation.Id,
			quotation.Premium?.AmountMinor / 100m,
			quotation.Excess?.AmountMinor / 100m,
			quotation.Decline?.Message
		);
	}

	public async Task<string> ActivateAsync(PolicyPaidFor policy, CancellationToken cancel) {
		using var client = http.CreateClient();
		var token = await GetTokenAsync(client, cancel);
		var url = $"{configuration["Capybara:Url"]}/v2/quotations/{policy.QuoteReference}/policy";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", token) },
			Content = JsonContent.Create(new { policy.PaymentReference }, options: snakeCase)
		}, cancel);
		response.EnsureSuccessStatusCode();
		var reply = await response.Content.ReadFromJsonAsync<Reply<Policy>>(snakeCase, cancel);
		return reply!.Data.PolicyId;
	}

	private async Task<string> GetTokenAsync(HttpClient client, CancellationToken cancel) {
		var tokenUrl = $"{configuration["Capybara:Url"]}/oauth/token";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, tokenUrl) {
			Content = new FormUrlEncodedContent([
				new("grant_type", "client_credentials"),
				new("client_id", configuration["Capybara:ClientId"]),
				new("client_secret", configuration["Capybara:ClientSecret"])
			])
		}, cancel);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<TokenReply>(snakeCase, cancel))!.AccessToken;
	}
}