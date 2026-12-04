using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Nexus.Web.Data;
using Nexus.Web.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/Login";
    o.Cookie.Name = "Nexus.Auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.SlidingExpiration = true;
});
builder.Services.AddAuthorization();
var sql = builder.Configuration.GetConnectionString("NexusSql");
builder.Services.AddDbContext<NexusDbContext>(o =>
{
    if (!string.IsNullOrWhiteSpace(sql)) o.UseSqlServer(sql);
    else o.UseSqlite(builder.Configuration.GetConnectionString("LocalSqlite") ?? "Data Source=nexus-local.db");
});
builder.Services.AddSingleton<StorageService>();
builder.Services.AddSingleton<QueueService>();
builder.Services.AddSingleton<TelemetryService>();
builder.Services.AddApplicationInsightsTelemetry();

var app = builder.Build();
var developmentDemoPassword = app.Configuration["DevelopmentDemoPassword"];
if (app.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(developmentDemoPassword))
    app.Logger.LogWarning("DevelopmentDemoPassword is not configured. New local databases will not be seeded with demo accounts.");
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NexusDbContext>();
    db.Database.EnsureCreated();
    await SeedData.InitializeAsync(
        db,
        app.Environment.IsDevelopment(),
        app.Configuration["BootstrapAdminUsername"],
        app.Configuration["BootstrapAdminPassword"],
        developmentDemoPassword);
}
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); }
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
