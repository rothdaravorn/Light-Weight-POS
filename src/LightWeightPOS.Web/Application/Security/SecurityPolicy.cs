using LightWeightPOS.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Security;

/// <summary>
/// Holds the runtime copy of the configurable password and lockout policy so Identity options
/// can reflect settings changes without restarting the application.
/// </summary>
public sealed class SecurityPolicyStore
{
    private readonly object _gate = new();

    public int PasswordMinLength { get; private set; } = 10;
    public bool PasswordRequireUppercase { get; private set; } = true;
    public bool PasswordRequireLowercase { get; private set; } = true;
    public bool PasswordRequireDigit { get; private set; } = true;
    public bool PasswordRequireNonAlphanumeric { get; private set; } = true;
    public int MaxFailedLoginAttempts { get; private set; } = 5;
    public int LockoutMinutes { get; private set; } = 5;

    public void Update(StoreSettings settings)
    {
        lock (_gate)
        {
            PasswordMinLength = Math.Clamp(settings.PasswordMinLength, 6, 128);
            PasswordRequireUppercase = settings.PasswordRequireUppercase;
            PasswordRequireLowercase = settings.PasswordRequireLowercase;
            PasswordRequireDigit = settings.PasswordRequireDigit;
            PasswordRequireNonAlphanumeric = settings.PasswordRequireNonAlphanumeric;
            MaxFailedLoginAttempts = Math.Clamp(settings.MaxFailedLoginAttempts, 1, 50);
            LockoutMinutes = Math.Clamp(settings.LockoutMinutes, 1, 1440);
        }
    }

    public void Apply(IdentityOptions options)
    {
        lock (_gate)
        {
            options.Password.RequiredLength = PasswordMinLength;
            options.Password.RequiredUniqueChars = 1;
            options.Password.RequireUppercase = PasswordRequireUppercase;
            options.Password.RequireLowercase = PasswordRequireLowercase;
            options.Password.RequireDigit = PasswordRequireDigit;
            options.Password.RequireNonAlphanumeric = PasswordRequireNonAlphanumeric;

            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = MaxFailedLoginAttempts;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(LockoutMinutes);
        }
    }
}

/// <summary>
/// Live <see cref="IdentityOptions"/> that layers the configurable policy over safe defaults.
/// </summary>
public sealed class DynamicIdentityOptions : IOptions<IdentityOptions>
{
    private readonly IdentityOptions _options = new()
    {
        User = { RequireUniqueEmail = true },
        SignIn = { RequireConfirmedAccount = false, RequireConfirmedEmail = false }
    };

    public DynamicIdentityOptions(SecurityPolicyStore policy)
    {
        Policy = policy;
    }

    private SecurityPolicyStore Policy { get; }

    public IdentityOptions Value
    {
        get
        {
            Policy.Apply(_options);
            return _options;
        }
    }
}
