using FanVerse.Api.Authentication;
using FanVerse.Api.OpenApi;
using FanVerse.Api.Versioning;
using FanVerse.Application.Profiles;
using FanVerse.Infrastructure.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddFanVerseOpenApi();

builder.Services.AddControllersWithViews();
builder.Services.AddFanVerseApiVersioning();

var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "DefaultConnection is not configured.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString));
builder.Services.AddScoped<IUserProfileStore, EfUserProfileStore>();

builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = !builder.Environment.IsDevelopment() ||
            builder.Configuration.GetValue<bool>("Auth:Registration:Enabled");
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager();

builder.Services
    .AddAuthentication()
    .AddIdentityCookies();

builder.Services.AddOpenIddictServices(builder.Configuration, builder.Environment);
builder.Services.AddAccountRegistration(builder.Configuration, builder.Environment);

var app = builder.Build();

var registerLocalClient = app.Configuration.GetValue<bool>("Auth:RegisterLocalTestClient");
var registerLocalUser = app.Configuration.GetValue<bool>("Auth:RegisterLocalTestUser");
if (registerLocalClient || registerLocalUser)
{
    await using var registrationHost = app;

    if (!registrationHost.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("Local test registration requires the Development environment.");
    }

    if (registerLocalClient)
    {
        await LocalTestClientRegistration.RegisterAsync(registrationHost.Services);
        registrationHost.Logger.LogInformation("The fanverse-local OpenIddict client is ready.");
    }

    if (registerLocalUser)
    {
        await LocalTestUserRegistration.RegisterAsync(
            registrationHost.Services, connectionString, Environment.GetEnvironmentVariable("Auth__LocalTestPassword"));
        registrationHost.Logger.LogInformation("The local Identity test account is ready.");
    }

    return;
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();

app.Run();
