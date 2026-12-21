using soft.square.net.WebApi.Modules.Seo.UseCases.Notify;

namespace soft.square.net.WebApi.Modules.Seo.Web.Notify;

/// <summary>GET /notify/settings: what search engines are told, and with which engines. No secret is returned. Needs <c>seo.notify</c>.</summary>
public sealed class GetNotifySettings : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notify) =>
        notify.MapGet("/settings", HandleAsync)
            .RequirePermission(SeoPermissions.Notify)
            .WithName("Seo_GetNotifySettings")
            .WithSummary("The tenant's notification settings (no secrets).");

    private static async Task<Results<Ok<NotifySettingsDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetNotifySettingsQuery(), ct)).ToOkResult();
}

/// <summary>PUT /notify/settings: saves them; a new Google key is kept as a secret. Needs <c>seo.notify</c>.</summary>
public sealed class SaveNotifySettings : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notify) =>
        notify.MapPut("/settings", HandleAsync)
            .RequirePermission(SeoPermissions.Notify)
            .WithName("Seo_SaveNotifySettings")
            .WithSummary("Save the notification settings.");

    private static async Task<Results<Ok<NotifySettingsDto>, ProblemHttpResult>> HandleAsync(NotifySettingsInput settings, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SaveNotifySettingsCommand(settings), ct)).ToOkResult();
}

/// <summary>GET /notify/log?state=&amp;page=&amp;pageSize=: what was sent and what the engines answered, newest first. Needs <c>seo.notify</c>.</summary>
public sealed class ListNotifyLog : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notify) =>
        notify.MapGet("/log", HandleAsync)
            .RequirePermission(SeoPermissions.Notify)
            .WithName("Seo_ListNotifyLog")
            .WithSummary("The notifications to search engines, newest first.");

    private static async Task<Results<Ok<NotifyLogPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        string? state = null, int page = 1, int pageSize = 50) =>
        (await sender.Send(new ListNotifyLogQuery(state, page, pageSize), ct)).ToOkResult();
}

/// <summary>POST /notify/send-now: sends what is waiting now, one notification again, or the sitemaps. Needs <c>seo.notify</c>.</summary>
public sealed class SendNotifyNow : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notify) =>
        notify.MapPost("/send-now", HandleAsync)
            .RequirePermission(SeoPermissions.Notify)
            .WithName("Seo_SendNotifyNow")
            .WithSummary("Send the waiting notifications to the search engines now.");

    private static async Task<Results<Ok<SendNowResult>, ProblemHttpResult>> HandleAsync(SendNowInput input, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SendNowCommand(input), ct)).ToOkResult();
}
