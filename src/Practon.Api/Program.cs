using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Practon.Api.Filters;
using Practon.Infrastructure.Data;
using Practon.Infrastructure.Identity;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<PractonDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("PractonDb")));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<PractonDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "Practon.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Events.OnRedirectToLogin = ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = ctx =>
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", p => p.RequireRole("Administrator"));
    options.AddPolicy("StudentOnly", p => p.RequireRole("Student"));
});

builder.Services.AddScoped<FirstLoginPasswordChangeFilter>();
builder.Services.AddControllers(options =>
{
    options.Filters.AddService<FirstLoginPasswordChangeFilter>();
});

var app = builder.Build();

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await DbInitializer.SeedAsync(app.Services);

app.Run();