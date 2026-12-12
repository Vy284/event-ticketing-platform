using System.Diagnostics;

namespace Checkout.Middleware;

public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _log;

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> log)
    {
        _next = next; _log = log;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        // Bỏ qua file tĩnh (css, js, ảnh) cho log gọn
        if (Path.HasExtension(ctx.Request.Path.Value)) { await _next(ctx); return; }

        var sw = Stopwatch.StartNew();
        try
        {
            await _next(ctx);
        }
        finally
        {
            sw.Stop();
            _log.LogInformation("{Method} {Path} -> {Status} ({Ms} ms) user={User}",
                ctx.Request.Method, ctx.Request.Path, ctx.Response.StatusCode,
                sw.ElapsedMilliseconds, ctx.User.Identity?.Name ?? "anonymous");
        }
    }
}