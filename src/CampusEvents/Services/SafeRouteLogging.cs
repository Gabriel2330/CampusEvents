using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CampusEvents.Services;

internal sealed class SafeRouteLogging : IHttpLoggingInterceptor
{
    public ValueTask OnRequestAsync(HttpLoggingInterceptorContext context) => ValueTask.CompletedTask;

    public ValueTask OnResponseAsync(HttpLoggingInterceptorContext context)
    {
        // Endpoint metadata is application-owned. Never copy raw paths or route parameter values.
        var action = context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        context.AddParameter("Route", action is null ? "unclassified" : $"/{action.ControllerName}/{action.ActionName}");
        return ValueTask.CompletedTask;
    }
}
