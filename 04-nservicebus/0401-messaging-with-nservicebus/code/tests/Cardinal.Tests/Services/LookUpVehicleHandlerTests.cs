using System.Net;
using System.Text.Json;
using Cardinal.Messages;
using Cardinal.VehicleService;

namespace Cardinal.Tests.Services;

public sealed class LookUpVehicleHandlerTests()
	: ServiceTest(("VehicleInformation:Url", "http://localhost:5236")) {
	private readonly LookUpVehicle command = new(Guid.NewGuid(), "AB12CDE");

	[Fact]
	public async Task A_car_is_found()
		=> (await LookUp())
			.ShouldBe(new VehicleFound(
				command.QuoteRequestId,
				"AB12CDE",
				"SEAT",
				"IBIZA",
				"Black",
				"Petrol",
				"Hatchback",
				"Manual",
				2012,
				1198
			));

	[Fact]
	public async Task If_the_service_is_down_the_message_fails() {
		External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);

		await Should.ThrowAsync<HttpRequestException>(LookUp);

		Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task A_garbage_reply_fails_too() {
		External.Get(FakeExternalServices.VEHICLE, "{ \"registr");

		await Should.ThrowAsync<JsonException>(LookUp);
	}

	[Fact]
	public async Task A_registration_that_isnt_valid_is_an_answer_and_not_a_failure() {
		External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.BadRequest);

		(await LookUp()).ShouldBe(new VehicleNotRecognised(command.QuoteRequestId));

		External.Requests.Count.ShouldBe(1);
	}

	private Task<object> LookUp() => Handle<LookUpVehicleHandler, LookUpVehicle>(command);
}