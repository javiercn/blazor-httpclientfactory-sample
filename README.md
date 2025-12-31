# Accessing AuthenticationStateProvider from a DelegatingHandler in Blazor Server

## The Problem

In Blazor Server apps, `IHttpClientFactory` creates `DelegatingHandler` instances in a **separate DI scope**. This means if you inject `AuthenticationStateProvider` into your handler, it won't have access to the current user's authentication state from the Blazor circuit.

## The Solution

Use **Keyed DI** to register a custom `HttpClient` that wraps the base client with your handler resolved from the **current application scope**.

---

## Step 1: Create ApplicationScopeHttpClientExtensions.cs

**Services/ApplicationScopeHttpClientExtensions.cs:**

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace BlazorApp.Services;

public static class ApplicationScopeHttpClientExtensions
{
    public static readonly HttpRequestOptionsKey<IServiceProvider> ApplicationScopeKey = new("ApplicationScope");

    public static IHttpClientBuilder AddApplicationScopeHandler(this IHttpClientBuilder builder)
    {
        var name = builder.Name;

        builder.Services.AddTransient<ApplicationScopeHandler>();

        builder.Services.AddKeyedScoped<HttpClient>(name, (sp, key) =>
        {
            var handler = sp.GetRequiredService<ApplicationScopeHandler>();
            handler.InnerHandler = sp.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);

            var client = new HttpClient(handler, disposeHandler: false);

            var options = sp.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(name);
            foreach (var action in options.HttpClientActions)
            {
                action(client);
            }

            return client;
        });

        return builder;
    }
}

public class ApplicationScopeHandler(IServiceProvider serviceProvider) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        request.Options.Set(ApplicationScopeHttpClientExtensions.ApplicationScopeKey, serviceProvider);
        return base.SendAsync(request, cancellationToken);
    }
}

public class AuthenticationStateHandler : DelegatingHandler
{
    private ClaimsPrincipal? _user;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (_user is null)
        {
            if (request.Options.TryGetValue(ApplicationScopeHttpClientExtensions.ApplicationScopeKey, out var sp))
            {
                var authStateProvider = sp.GetService<AuthenticationStateProvider>();
                if (authStateProvider is not null)
                {
                    _user = (await authStateProvider.GetAuthenticationStateAsync()).User;
                }
            }
        }

        if (_user?.Identity?.IsAuthenticated == true)
        {
            request.Headers.TryAddWithoutValidation("X-USER-IDENTITY-NAME", _user.Identity.Name);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
```

---

## Step 2: Register in Program.cs

```csharp
builder.Services.AddHttpClient("ExternalApi", client =>
{
    client.BaseAddress = new Uri("http://localhost:5209");
})
.AddApplicationScopeHandler();
```

---

## Step 3: Inject in Components using Keyed DI

```razor
@using Microsoft.Extensions.DependencyInjection

@code {
    [Inject(Key = "ExternalApi")]
    public HttpClient Http { get; set; } = default!;

    private async Task CallApiAsync()
    {
        var response = await Http.GetAsync("/api/endpoint");
    }
}
```

---

## How It Works

1. **Base client configuration**: `AddHttpClient("ExternalApi", ...)` registers the named client with `IHttpClientFactory`
2. **Keyed registration**: `AddApplicationScopeHandler()` registers a keyed `HttpClient` with the same name
3. **Scope-aware handler**: When resolved, the handler comes from the **current scope**, giving it access to `AuthenticationStateProvider`
4. **Handler caching**: Uses `IHttpMessageHandlerFactory` to get the cached `HttpMessageHandler`, preserving connection pooling
5. **Config reuse**: Applies the same `HttpClientFactoryOptions` configuration as the base client
