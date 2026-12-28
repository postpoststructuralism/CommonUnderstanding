using System.Reflection;
using System.Security.Claims;
using CommonUnderstanding.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CommonUnderstanding.Tests.Controllers;

public class AccountCookieValidationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LandingPageRetriesSqlResumeAndUsesOnlyValidatedIdentity(bool recovers)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = CreateContext(services, HttpMethods.Get, publicLanding: true);
        var identity = context.Principal;
        var sqlFailure = new InvalidOperationException("Transient query failure", CreateSqlException(40613));
        var attempts = 0;
        var delays = new List<TimeSpan>();
        var sliding = new CookieSlidingExpirationContext(context.HttpContext, context.Scheme, context.Options,
            new AuthenticationTicket(identity!, context.Scheme.Name), TimeSpan.FromDays(20), TimeSpan.FromDays(10))
        {
            ShouldRenew = true
        };
        await AccountCookieValidation.DeferSlidingExpirationAsync(sliding);
        Assert.False(sliding.ShouldRenew);

        await AccountCookieValidation.ValidateAsync(context, (id, _) =>
        {
            Assert.Equal("user-1", id);
            return ++attempts == 4 && recovers ? Task.FromResult(true) : Task.FromException<bool>(sqlFailure);
        }, wait =>
        {
            delays.Add(wait);
            return Task.CompletedTask;
        });

        Assert.Equal(4, attempts);
        Assert.Equal(new[] { 2d, 4d, 8d }, delays.Select(delay => delay.TotalSeconds));
        Assert.Same(recovers ? identity : null, context.Principal);
        Assert.Equal(recovers, context.ShouldRenew);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProtectedReadRetriesWithoutAcceptingAnUnverifiedOwner(bool recovers)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = CreateContext(services, HttpMethods.Get, publicLanding: false);
        context.HttpContext.SetEndpoint(new Endpoint(null,
            new EndpointMetadataCollection(new RetryAccountValidationWhileSqlResumesAttribute()), "World Events"));
        var identity = context.Principal;
        var attempts = 0;
        await AccountCookieValidation.ValidateAsync(context, (_, _) => ++attempts == 4 && recovers
            ? Task.FromResult(true) : Task.FromException<bool>(CreateSqlException(40613)), _ => Task.CompletedTask);

        Assert.Equal(4, attempts);
        Assert.Same(recovers ? identity : null, context.Principal);
        Assert.Equal(!recovers, AccountCookieValidation.IsTemporarilyUnavailable(context.HttpContext));
        Assert.False(context.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Theory]
    [InlineData("GET", false, 40613)]
    [InlineData("POST", true, 40613)]
    [InlineData("GET", true, 18456)]
    public async Task NonLandingRequestsAndOtherSqlErrorsDoNotDegradeToGuest(string method, bool publicLanding, int error)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = CreateContext(services, method, publicLanding);
        var failure = CreateSqlException(error);

        var thrown = await Assert.ThrowsAsync<SqlException>(() => AccountCookieValidation.ValidateAsync(context,
            (_, _) => Task.FromException<bool>(failure), _ => throw new InvalidOperationException("Unexpected retry")));

        Assert.Same(failure, thrown);
    }

    private static CookieValidatePrincipalContext CreateContext(IServiceProvider services, string method, bool publicLanding)
    {
        const string scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = method;
        if (publicLanding)
            http.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new RenderAsGuestWhileSqlResumesAttribute()), "Landing"));

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], scheme));
        return new CookieValidatePrincipalContext(http, new AuthenticationScheme(scheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(), new AuthenticationTicket(principal, scheme));
    }

    private static SqlException CreateSqlException(int number)
    {
        const BindingFlags nonPublicInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        var constructor = typeof(SqlError).GetConstructors(nonPublicInstance).First();
        var arguments = constructor.GetParameters().Select(parameter => parameter.Position == 0 ? number
            : parameter.ParameterType == typeof(string) ? (object)string.Empty
            : parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null).ToArray();
        var errors = (SqlErrorCollection)Activator.CreateInstance(typeof(SqlErrorCollection), nonPublic: true)!;
        typeof(SqlErrorCollection).GetMethod("Add", nonPublicInstance)!.Invoke(errors, [constructor.Invoke(arguments)]);
        return (SqlException)typeof(SqlException).GetMethod("CreateException", BindingFlags.Static | BindingFlags.NonPublic,
            [typeof(SqlErrorCollection), typeof(string)])!.Invoke(null, [errors, "16.0"])!;
    }
}
