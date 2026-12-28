using Azure.Core;
using Azure.Identity;

namespace CommonUnderstanding.Services.Storage;

public static class AzureCredentialFactory
{
    public static TokenCredential Create(IHostEnvironment environment) =>
        environment.IsDevelopment()
            ? new DefaultAzureCredential()
            : new ManagedIdentityCredential(new ManagedIdentityCredentialOptions());
}
