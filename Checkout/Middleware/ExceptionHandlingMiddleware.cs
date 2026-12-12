namespace Checkout.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _log;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> log, IHostEnvironment env)
    {
        _next = next; _log = log; _env = env;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Lỗi chưa xử lý: {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            if (ctx.Response.HasStarted) throw;

            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                // API: trả JSON gọn
                ctx.Response.Clear();
                ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await ctx.Response.WriteAsJsonAsync(new
                {
                    status = 500,
                    title = "Đã xảy ra lỗi hệ thống. Vui lòng thử lại.",
                    traceId = ctx.TraceIdentifier
                });
                return;
            }

            if (_env.IsDevelopment()) throw;      // giữ trang lỗi chi tiết khi lập trình
            ctx.Response.Redirect("/Home/Error"); // trang người dùng: chuyển tới trang lỗi gọn
        }
    }
}