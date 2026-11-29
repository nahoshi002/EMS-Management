using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Ems.Modules.Security.Infrastructure.Auth;

/// <summary>
/// HTML của trang đăng nhập/đổi mật khẩu (KT-01). Không script, CSS ở tệp riêng – hợp CSP "script-src 'self'" của nginx.
/// Mọi giá trị đưa vào trang đều qua HtmlEncoder.
/// </summary>
internal static class AccountPages
{
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All); // giữ tiếng Việt đọc được, vẫn escape ký tự HTML

    public const string Css = """
        *{box-sizing:border-box}
        body{margin:0;font-family:"Segoe UI",Roboto,Arial,sans-serif;background:#f0f2f5;color:#1f1f1f;display:flex;min-height:100vh;align-items:center;justify-content:center;padding:16px}
        main{background:#fff;border-radius:8px;box-shadow:0 2px 12px rgba(0,0,0,.08);padding:32px 28px;width:100%;max-width:400px}
        h1{font-size:20px;margin:0 0 4px}
        p.sub{color:#595959;margin:0 0 24px;font-size:14px}
        label{display:block;font-size:14px;margin:16px 0 6px}
        input{width:100%;padding:9px 11px;font-size:15px;border:1px solid #d9d9d9;border-radius:6px}
        input:focus{outline:none;border-color:#1677ff;box-shadow:0 0 0 2px rgba(22,119,255,.15)}
        button,a.btn{display:block;width:100%;margin-top:24px;padding:10px;font-size:15px;border:0;border-radius:6px;background:#1677ff;color:#fff;cursor:pointer;text-align:center;text-decoration:none}
        a.btn.secondary{background:#fff;color:#1f1f1f;border:1px solid #d9d9d9;margin-top:12px}
        .msg{padding:10px 12px;border-radius:6px;font-size:14px;margin-bottom:8px}
        .error{background:#fff2f0;border:1px solid #ffccc7;color:#a8071a}
        .warn{background:#fffbe6;border:1px solid #ffe58f;color:#874d00}
        .info{background:#e6f4ff;border:1px solid #91caff;color:#003eb3}
        ul.rules{font-size:13px;color:#595959;padding-left:18px;margin:12px 0 0}
        """;

    public static string Login(string antiforgery, string returnUrl, string? companyCode, string? loginName, string? error, string? warning)
    {
        var body = new StringBuilder();
        body.Append("<h1>Đăng nhập EMS</h1><p class=\"sub\">EMS NAH Management</p>");
        AppendMessage(body, "error", error);
        AppendMessage(body, "warn", warning);
        body.Append($"<form method=\"post\" action=\"{AccountEndpoints.LoginPath}\" autocomplete=\"on\">");
        body.Append(Hidden("__af", antiforgery)).Append(Hidden("returnUrl", returnUrl));
        body.Append(Input("companyCode", "Mã công ty", "text", companyCode, "organization", autofocus: string.IsNullOrEmpty(companyCode)));
        body.Append(Input("loginName", "Tên đăng nhập", "text", loginName, "username", autofocus: !string.IsNullOrEmpty(companyCode) && string.IsNullOrEmpty(loginName)));
        body.Append(Input("password", "Mật khẩu", "password", null, "current-password", autofocus: !string.IsNullOrEmpty(loginName)));
        body.Append("<button type=\"submit\">Đăng nhập</button></form>");
        return Layout("Đăng nhập", body.ToString());
    }

    public static string ChangePassword(string antiforgery, string returnUrl, string loginName, string? reason, string? error)
    {
        var body = new StringBuilder();
        body.Append("<h1>Đổi mật khẩu</h1>");
        body.Append($"<p class=\"sub\">Tài khoản {Encoder.Encode(loginName)}</p>");
        AppendMessage(body, "info", reason);
        AppendMessage(body, "error", error);
        body.Append($"<form method=\"post\" action=\"{AccountEndpoints.ChangePasswordPath}\">");
        body.Append(Hidden("__af", antiforgery)).Append(Hidden("returnUrl", returnUrl));
        body.Append(Input("currentPassword", "Mật khẩu hiện tại", "password", null, "current-password", autofocus: true));
        body.Append(Input("newPassword", "Mật khẩu mới", "password", null, "new-password"));
        body.Append(Input("confirmPassword", "Nhập lại mật khẩu mới", "password", null, "new-password"));
        body.Append("<ul class=\"rules\"><li>Tối thiểu 8 ký tự</li><li>Có ít nhất 1 chữ in hoa</li><li>Có ít nhất 1 ký tự đặc biệt (vd ! @ # $ %)</li>"
                    + "<li>Khác mật khẩu hiện tại</li></ul>");
        body.Append("<button type=\"submit\">Đổi mật khẩu</button></form>");
        return Layout("Đổi mật khẩu", body.ToString());
    }

    public static string Expiring(int days, string changeUrl, string continueUrl)
    {
        var body = new StringBuilder();
        body.Append("<h1>Mật khẩu sắp hết hạn</h1>");
        AppendMessage(body, "warn", $"Mật khẩu của bạn hết hạn sau {days} ngày. Sau thời hạn này bạn phải đổi mật khẩu mới đăng nhập được.");
        body.Append($"<a class=\"btn\" href=\"{Encoder.Encode(changeUrl)}\">Đổi ngay</a>");
        body.Append($"<a class=\"btn secondary\" href=\"{Encoder.Encode(continueUrl)}\">Để sau</a>");
        return Layout("Mật khẩu sắp hết hạn", body.ToString());
    }

    public static string Message(string title, string text, string? linkUrl = null, string? linkText = null)
    {
        var body = new StringBuilder();
        body.Append($"<h1>{Encoder.Encode(title)}</h1>");
        AppendMessage(body, "info", text);
        if (linkUrl is not null) body.Append($"<a class=\"btn\" href=\"{Encoder.Encode(linkUrl)}\">{Encoder.Encode(linkText ?? "Tiếp tục")}</a>");
        return Layout(title, body.ToString());
    }

    // Cùng biểu tượng với SPA (web/index.html) – không có thì trình duyệt tự gọi /favicon.ico (404).
    private const string Favicon = "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'%3E%3Crect width='32' height='32' rx='6' fill='%231765ad'/%3E%3Ctext x='16' y='22' font-family='Arial' font-size='14' font-weight='bold' fill='white' text-anchor='middle'%3EEMS%3C/text%3E%3C/svg%3E";

    private static string Layout(string title, string body) => $"""
        <!doctype html>
        <html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="robots" content="noindex"><title>{Encoder.Encode(title)} · EMS</title>
        <link rel="icon" type="image/svg+xml" href="{Favicon}">
        <link rel="stylesheet" href="{AccountEndpoints.CssPath}"></head>
        <body><main>{body}</main></body></html>
        """;

    private static void AppendMessage(StringBuilder body, string kind, string? text)
    {
        if (!string.IsNullOrEmpty(text)) body.Append($"<div class=\"msg {kind}\" role=\"alert\">{Encoder.Encode(text)}</div>");
    }

    private static string Hidden(string name, string value) =>
        $"<input type=\"hidden\" name=\"{name}\" value=\"{Encoder.Encode(value)}\">";

    private static string Input(string name, string label, string type, string? value, string autocomplete, bool autofocus = false) =>
        $"<label for=\"{name}\">{Encoder.Encode(label)}</label><input id=\"{name}\" name=\"{name}\" type=\"{type}\" autocomplete=\"{autocomplete}\" required"
        + (value is null ? "" : $" value=\"{Encoder.Encode(value)}\"")
        + (autofocus ? " autofocus" : "") + ">";
}
