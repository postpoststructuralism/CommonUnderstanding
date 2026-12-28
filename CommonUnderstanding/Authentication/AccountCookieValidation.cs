using System.Security.Claims;
using CommonUnderstanding.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CommonUnderstanding.Authentication;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RenderAsGuestWhileSqlResumesAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RetryAccountValidationWhileSqlResumesAttribute : Attribute;

internal static class AccountCookieValidation
{
    private static readonly object PendingRenewal = new();
    private static readonly object TemporarilyUnavailable = new();

    public static bool IsTemporarilyUnavailable(HttpContext context) => context.Items.ContainsKey(TemporarilyUnavailable);

    public static Task DeferSlidingExpirationAsync(CookieSlidingExpirationContext context)
    {
        context.HttpContext.Items[PendingRenewal] = context.ShouldRenew;
        context.ShouldRenew = false;
        return Task.CompletedTask;
    }

    public static Task ValidateAsync(CookieValidatePrincipalContext context) => ValidateAsync(
        context,
        (id, ct) => context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>()
            .UserAccounts.AnyAsync(account => account.Id == id, ct),
        delay => Task.Delay(delay, context.HttpContext.RequestAborted));

    internal static async Task ValidateAsync(
        CookieValidatePrincipalContext context,
        Func<string, CancellationToken, Task<bool>> accountExists,
        Func<TimeSpan, Task> delay)
    {
        var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var request = context.HttpContext.Request;
        var metadata = context.HttpContext.GetEndpoint()?.Metadata;
        var safeRead = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
        var allowGuest = safeRead && metadata?.GetMetadata<RenderAsGuestWhileSqlResumesAttribute>() != null;
        var retryProtected = safeRead && metadata?.GetMetadata<RetryAccountValidationWhileSqlResumesAttribute>() != null;

        if (!string.IsNullOrWhiteSpace(userId))
        {
            for (var retry = 0; ; retry++)
            {
                try
                {
                    if (await accountExists(userId, context.HttpContext.RequestAborted))
                    {
                        context.ShouldRenew = context.HttpContext.Items.TryGetValue(PendingRenewal, out var renew) && renew is true;
                        return;
                    }

                    break;
                }
                catch (Exception ex) when ((allowGuest || retryProtected) && (ex is SqlException { Number: 40613 }
                    || ex is InvalidOperationException { InnerException: SqlException { Number: 40613 } }))
                {
                    if (retry < 3)
                    {
                        await delay(TimeSpan.FromSeconds(2 << retry));
                        continue;
                    }

                    context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                        .CreateLogger(typeof(AccountCookieValidation).FullName!)
                        .LogWarning(ex, "Account validation is temporarily unavailable while Azure SQL resumes.");
                    if (retryProtected)
                    {
                        context.HttpContext.Items[TemporarilyUnavailable] = true;
                    }
                    // Reject this request's identity without deleting the cookie. A later request must validate it again.
                    context.RejectPrincipal();
                    return;
                }
            }
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
    }
}
