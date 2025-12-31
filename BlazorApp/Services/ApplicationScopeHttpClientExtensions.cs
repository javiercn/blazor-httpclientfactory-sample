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
