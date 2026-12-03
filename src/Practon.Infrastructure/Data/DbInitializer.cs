using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Practon.Domain.Entities;
using Practon.Domain.Enums;
using Practon.Infrastructure.Identity;

namespace Practon.Infrastructure.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PractonDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        await context.Database.MigrateAsync();

        string[] roles = ["Administrator", "Student"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        const string adminEmail = "admin@practon.local";
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser is null)
        {
            adminUser = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true,
                FullName = "Platform Administrator",
                IsActive = true,
                MustChangePassword = false
            };
            var result = await userManager.CreateAsync(adminUser, "Admin@Practon2026!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, "Administrator");
            }
        }

        if (!await context.PlatformSettings.AnyAsync())
        {
            context.PlatformSettings.Add(new PlatformSetting());
            await context.SaveChangesAsync();
        }

        if (!await context.TrainingSystems.AnyAsync())
        {
            var systems = new List<TrainingSystem>
            {
                new() { Code = "WEB", Name = "Corporate Website", Description = "Public-facing organization site", DisplayOrder = 1 },
                new() { Code = "STORE", Name = "E-Commerce", Description = "Orders, prices, coupons and sessions", DisplayOrder = 2 },
                new() { Code = "PORTAL", Name = "Customer Portal", Description = "Customer projects, documents and APIs", DisplayOrder = 3 },
                new() { Code = "INTRA", Name = "Employee Intranet", Description = "Employee identity and internal access", DisplayOrder = 4 },
                new() { Code = "CRM", Name = "CRM", Description = "Sales records and privileges", DisplayOrder = 5 },
                new() { Code = "HR", Name = "Human Resources", Description = "Personnel, payroll and approvals", DisplayOrder = 6 },
                new() { Code = "FIN", Name = "Finance", Description = "Invoices, transactions and permissions", DisplayOrder = 7 },
                new() { Code = "HELP", Name = "IT Helpdesk", Description = "Tickets, attachments and reset workflow", DisplayOrder = 8 },
                new() { Code = "FILE", Name = "File Center", Description = "Files, shares, versions and permissions", DisplayOrder = 9 },
                new() { Code = "API", Name = "Developer / API Portal", Description = "API functions, inventory and SSRF", DisplayOrder = 10 },
                new() { Code = "ADMIN", Name = "Administration Portal", Description = "Admin permissions, logging and dangerous actions", DisplayOrder = 11 }
            };

            context.TrainingSystems.AddRange(systems);
            await context.SaveChangesAsync();

            var webSystem = systems.First(s => s.Code == "WEB");
            var lab = new Lab
            {
                LabCode = "WEB-01",
                PrimarySystemId = webSystem.Id,
                Track = LabTrack.Application,
                PublicationStatus = PublicationStatus.Published,
                DisplayOrder = 1,
                CreatedById = adminUser.Id
            };
            context.Labs.Add(lab);
            await context.SaveChangesAsync();

            var version = new LabVersion
            {
                LabId = lab.Id,
                VersionNumber = 1,
                Title = "Information Disclosure",
                Objective = "Discover public training metadata exposed on the Corporate Website.",
                TaskDescription = "Inspect the public endpoints and headers of the Corporate Website target and submit the discovered disclosure artifact.",
                ReviewRubricPrivate = "Verify student identified the leaked internal server header or metadata endpoint.",
                Difficulty = LabDifficulty.Beginner,
                Points = 50,
                MaxAttempts = 5,
                PublishedUtc = DateTimeOffset.UtcNow
            };
            context.LabVersions.Add(version);
            await context.SaveChangesAsync();

            lab.CurrentVersionId = version.Id;
            await context.SaveChangesAsync();
        }
    }
}