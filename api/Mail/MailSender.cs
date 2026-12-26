using System.Net;
using System.Net.Mail;
using System.Text;

namespace Bpm.Api.Mail;

/// <summary>設定檔的 Mail 區段。</summary>
public sealed class MailOptions
{
    public const string Simulate = "Simulate", Smtp = "Smtp";
    public string Mode { get; set; } = Simulate;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool Tls { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
    public string FromName { get; set; } = "表單流程";
    /// <summary>信裡「打開案件」的網址開頭，例如 https://bpm.example.com。空的就不放連結。</summary>
    public string SiteUrl { get; set; } = "";
    /// <summary>信用哪個語系寫。收信的人不一定是操作的人，所以不跟著畫面走。</summary>
    public string Lang { get; set; } = L.Source;
    /// <summary>測試真的寄信時填：不管寫給誰，全部寄到這一個信箱。</summary>
    public string RedirectTo { get; set; } = "";
}

/// <summary>寄出一封信。要換成別的寄信服務（SendGrid、公司的 API…），實作這個，在 AddMail 加一個 case。</summary>
public interface IMailSender
{
    /// <summary>只是模擬，沒有真的寄。</summary>
    bool Simulated => false;
    /// <summary>寄不出去就丟例外，MailRoom 會晚點再試。</summary>
    Task SendAsync(string address, string name, string subject, string body, CancellationToken ct);
}

public sealed class SimulatedMail : IMailSender
{
    public bool Simulated => true;
    public Task SendAsync(string address, string name, string subject, string body, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>用公司的 SMTP 寄。加密走 STARTTLS（587），不支援一連上就加密的 465。</summary>
public sealed class SmtpMail(MailOptions options) : IMailSender
{
    public async Task SendAsync(string address, string name, string subject, string body, CancellationToken ct)
    {
        using var client = new SmtpClient(options.Host, options.Port) { EnableSsl = options.Tls };
        if (options.User.Length > 0) client.Credentials = new NetworkCredential(options.User, options.Password);
        using var mail = new MailMessage(new MailAddress(options.From, options.FromName, Encoding.UTF8), new MailAddress(address, name, Encoding.UTF8))
        {
            Subject = subject, SubjectEncoding = Encoding.UTF8, Body = body, BodyEncoding = Encoding.UTF8, IsBodyHtml = false,
        };
        await client.SendMailAsync(mail, ct);
    }
}

public static class MailSetup
{
    public static void AddMail(this IServiceCollection services, IConfiguration config)
    {
        var options = config.GetSection("Mail").Get<MailOptions>() ?? new();
        services.AddSingleton(options);
        switch (options.Mode)
        {
            case MailOptions.Simulate: services.AddSingleton<IMailSender, SimulatedMail>(); break;
            case MailOptions.Smtp:
                if (options.Host.Length == 0 || options.From.Length == 0) throw new InvalidOperationException("Mail:Mode 是 Smtp 時，Mail:Host 和 Mail:From 都要填。");
                services.AddSingleton<IMailSender, SmtpMail>();
                break;
            default: throw new InvalidOperationException($"不認得 Mail:Mode「{options.Mode}」，可以填 Simulate 或 Smtp。");
        }
        services.AddScoped<Postman>();
        services.AddHostedService<MailRoom>();
    }
}
