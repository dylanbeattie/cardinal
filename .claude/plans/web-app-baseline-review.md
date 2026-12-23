# Code Review: sketches/Cardinal.WebApp as the .NET 11 Baseline

## Context

`sketches/Cardinal.WebApp` will be the starting point for the Cardinal web app. We want it to be small, idiomatic
.NET 11 MVC, in the same style as the rest of the repository. The review found no bugs in how the pages work, but it's
still mostly the stock template, with redundant code, weak error pages and no shared code style.

Decisions made:
- Keep jQuery and its validation libraries, ready for the quote forms.
- Leave `/elements` available in every environment.
- Change `sketches/` only. Episode 0102 stays as it is.
- Match the external services' code style (tabs, opening braces on the same line).

## Review Findings

| Finding | Action |
|---|---|
| `UseRouting()` and `UseAuthorization()` are redundant: `WebApplication` adds both when needed | Delete |
| Unknown URLs give a blank 404 | Add a status code page |
| The error page tells visitors to switch to Development mode | Rewrite it |
| `ErrorViewModel` is a mutable class with a helper property | Make it a record |
| One-line actions have full bodies | Use expression bodies |
| `appsettings.Development.json` repeats `appsettings.json` | Delete |
| Empty `importmap`, `asp-area=""` with no areas, hardcoded 2026 | Remove, or compute the year |
| `site.js` repeats the 480px breakpoint from Sass | Detect the hidden menu button instead |
| `const string image` breaks the naming rule for constants | Rename to `IMAGE` |
| No `.editorconfig`, `global.json` or solution file | Add |

### .NET 11 Features: Use Now or Later

- **Now:** target `net11.0` with its default C# 15, and pin the SDK. Runtime async needs no code from us.
- **Already in use:** `MapStaticAssets` and `WithStaticAssets`.
- **First form:** .NET 11 has automatic CSRF protection based on `Sec-Fetch-Site` and `Origin`. The docs don't say
  whether it covers an MVC action with no antiforgery attribute. Test a cross-site POST then, before deciding
  whether we need `AutoValidateAntiforgeryTokenAttribute`. No change now.
- **Quotes:** a C# 15 union or closed hierarchy suits quoted / declined / unavailable. No change now.
- **Aspire episode:** ASP.NET Core 11 emits standard OpenTelemetry HTTP tags itself. No change now.

## Changes

All under `sketches/`.

1. **Shared configuration**
   - Copy `.editorconfig` and `global.json` from `external-services/code/` into `sketches/`.
   - Add `sketches/Cardinal.slnx`, containing the web app.

2. **`Program.cs`**: remove the redundant middleware and template comments, leaving:

   ```csharp
   var builder = WebApplication.CreateBuilder(args);
   builder.Services.AddControllersWithViews();
   #if DEBUG
   builder.Services.AddSassCompiler();
   #endif

   var app = builder.Build();
   if (!app.Environment.IsDevelopment()) {
   	app.UseExceptionHandler("/Home/Error");
   	app.UseHsts();
   }

   app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
   app.UseHttpsRedirection();
   app.MapStaticAssets();
   app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

   app.Run();
   ```

3. **Error handling**
   - `Models/ErrorViewModel.cs`: `public sealed record ErrorViewModel(int StatusCode, string RequestId);`
   - `HomeController.Error(int statusCode = 500)` passes both values to the view. Shorten the cache attribute to
     `[ResponseCache(NoStore = true)]`.
   - `Views/Shared/Error.cshtml`: "Page not found" for a 404, otherwise a short apology. Show the request ID; remove the
     Development mode advice.

4. **Controllers**: expression-bodied actions in `HomeController` and `ElementsController`.

5. **Layout and script**
   - `_Layout.cshtml`: remove `importmap` and `asp-area=""`; use the current year in the footer.
   - `wwwroot/js/site.js`: on `resize`, close the menu if its button is no longer visible (`checkVisibility()`), so the
     breakpoint lives only in `Styles/_variables.scss`.

6. **Tidying**
   - `Views/Elements/Index.cshtml`: rename `image` to `IMAGE`.
   - Delete `appsettings.Development.json`.
   - Reformat our own files to follow `.editorconfig`, including removing byte order marks. Leave `wwwroot/lib` alone.

Nothing gets committed unless asked.

## Verification

Build and run in a scratch copy on a separate port, so a running copy of the app isn't disturbed.

1. Build from clean, with no compiled CSS present: no warnings or errors.
2. `dotnet format --verify-no-changes` passes.
3. Publish a Release build from clean and check that it includes `site.css`.
4. In Development and Production: `/`, `/Home/Privacy`, `/elements`, the CSS and the JavaScript all return 200.
5. An unknown URL returns status 404 with the "Page not found" page, in both environments.
6. In the scratch copy only, add an action that throws. In Production it returns status 500 with the friendly page.
7. In headless Chrome with touch input: the menu opens, closes and follows links at 375px, closes when the window grows
   past 480px, and shows as a row of links on wide layouts.

Afterwards, the running app needs a rebuild and restart to pick up the changes.
