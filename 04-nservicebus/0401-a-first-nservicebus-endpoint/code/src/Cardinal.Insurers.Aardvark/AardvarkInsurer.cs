using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Cardinal.Insurers.Common;
using Cardinal.Messages;

namespace Cardinal.Insurers.Aardvark;

/// <summary>JSON, basic authentication, and litres. Says no with a 422.</summary>
public class AardvarkInsurer(IHttpClientFactory http, IConfiguration configuration) : IInsurer {
	private record QuoteReply(
		string QuoteId,
		decimal? AnnualPremium,
		decimal? CompulsoryExcess,
		string? DeclineReason
	);
	private record PolicyReply(string PolicyNumber);

	public string Name => "Aardvark";

	public async Task<InsurerQuote> GetQuoteAsync(QuoteRequested request, CancellationToken cancel) {
		using var client = http.CreateClient();
		var url = $"{configuration["Aardvark:Url"]}/api/v1/quotes";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = Credentials },
			Content = JsonContent.Create(new {
				Driver = new {
					request.Driver.Title,
					request.Driver.FirstName,
					request.Driver.LastName,
					request.Driver.DateOfBirth,
					LicenceType = request.Driver.LicenceType switch {
						LicenceType.FullUk => "FULL_UK",
						LicenceType.FullUkAutomatic => "FULL_UK_AUTOMATIC",
						LicenceType.ProvisionalUk => "PROVISIONAL_UK",
						LicenceType.FullEu => "FULL_EU",
						LicenceType.FullEuropean => "FULL_EUROPEAN",
						_ => "FULL_INTERNATIONAL"
					},
					LicenceHeldYears = request.Driver.LicenceYears,
					NoClaimsBonusYears = request.Cover.NoClaimsYears
				},
				Vehicle = new {
					request.Car.Registration,
					request.Car.Make,
					request.Car.Model,
					request.Car.YearOfManufacture,
					// Aardvark wants litres, to one decimal place.
					EngineSizeLitres = Math.Round((request.Car.EngineSizeInCc ?? 0) / 1000m, 1),
					FuelType = request.Car.FuelType switch {
						FuelType.Petrol => "PETROL",
						FuelType.Diesel => "DIESEL",
						FuelType.Electric => "ELECTRIC",
						FuelType.Hybrid => "HYBRID",
						_ => "OTHER"
					},
					request.Car.Value
				},
				Cover = new {
					Type = request.Cover.CoverType switch {
						CoverType.Comprehensive => "COMPREHENSIVE",
						CoverType.ThirdPartyFireAndTheft => "THIRD_PARTY_FIRE_AND_THEFT",
						_ => "THIRD_PARTY_ONLY"
					},
					request.Cover.StartDate
				}
			})
		}, cancel);
		// 422 is how Aardvark says no. It's an answer, not an error.
		var declined = response.StatusCode == HttpStatusCode.UnprocessableEntity;
		if (!declined) response.EnsureSuccessStatusCode();
		var reply = await response.Content.ReadFromJsonAsync<QuoteReply>(cancel);

		return new(reply!.QuoteId, reply.AnnualPremium, reply.CompulsoryExcess, reply.DeclineReason);
	}

	public async Task<string> ActivateAsync(PolicyPaidFor policy, CancellationToken cancel) {
		using var client = http.CreateClient();
		var url = $"{configuration["Aardvark:Url"]}/api/v1/quotes/{policy.QuoteReference}/activate";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = Credentials },
			Content = JsonContent.Create(new { policy.PaymentReference })
		}, cancel);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<PolicyReply>(cancel))!.PolicyNumber;
	}

	private AuthenticationHeaderValue Credentials
		=> new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(
			$"{configuration["Aardvark:Username"]}:{configuration["Aardvark:Password"]}"
		)));
}