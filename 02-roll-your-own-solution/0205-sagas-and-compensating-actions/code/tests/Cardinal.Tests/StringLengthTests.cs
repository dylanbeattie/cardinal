using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;

namespace Cardinal.Tests;

public sealed class StringLengthTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public void Every_string_in_the_database_has_a_maximum_length()
		=> app.Query(db => db.Model.GetEntityTypes()
			.SelectMany(entity => entity.GetProperties())
			.Where(property => property.ClrType == typeof(string) && property.GetMaxLength() is null)
			.Select(property => $"{property.DeclaringType.ClrType.Name}.{property.Name}")
			.ToList()
		).ShouldBeEmpty();

	/// <summary>
	/// PostgreSQL refuses anything that's too long, so the forms have to catch it first.
	/// </summary>
	[Theory]
	[InlineData(typeof(RegistrationForm))]
	[InlineData(typeof(VehicleForm))]
	[InlineData(typeof(DriverForm))]
	[InlineData(typeof(RetrieveForm))]
	public void Forms_have_the_same_limits_as_the_database(Type form) {
		var fields = form.GetProperties()
			.Where(property => property.PropertyType == typeof(string))
			.ToList();

		fields.ShouldNotBeEmpty();
		foreach (var field in fields) {
			var column = typeof(QuoteRequest)
				.GetProperty(field.Name)!
				.GetCustomAttribute<MaxLengthAttribute>()!;
			var limit = field.GetCustomAttribute<StringLengthAttribute>().ShouldNotBeNull(field.Name);
			limit.MaximumLength.ShouldBe(column.Length, field.Name);
		}
	}

	public void Dispose() => app.Dispose();
}