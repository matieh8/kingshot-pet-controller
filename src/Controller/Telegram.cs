using System.Net.Http.Headers;

namespace Kingshot.Controller;

public sealed class Telegram
{
    readonly string token;
    readonly string chatId;
    readonly Log log;
    readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };

    public bool Enabled => !string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(chatId);

    public Telegram(string token, string chatId, Log log)
    {
        this.token = token;
        this.chatId = chatId;
        this.log = log;
    }

    public void Send(string message)
    {
        if (!Enabled) return;
        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["chat_id"] = chatId, ["text"] = message });
            using var response = client.PostAsync($"https://api.telegram.org/bot{token}/sendMessage", content).GetAwaiter().GetResult();
            if (response.IsSuccessStatusCode) log.Info("Telegram notification sent.");
            else log.Warn("Telegram rejected the message: " + response.StatusCode);
        }
        catch (Exception error)
        {
            log.Warn("Telegram notification failed: " + error.Message);
        }
    }

    /// <summary>Sends a frame as a photo so a remote reader can see what the controller saw.</summary>
    public void SendPhoto(Frame frame, string caption)
    {
        if (!Enabled) return;
        try
        {
            using var content = new MultipartFormDataContent();
            content.Add(new StringContent(chatId), "chat_id");
            content.Add(new StringContent(caption.Length > 1000 ? caption[..1000] : caption), "caption");
            var photo = new ByteArrayContent(frame.ToPng());
            photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(photo, "photo", "frame.png");
            using var response = client.PostAsync($"https://api.telegram.org/bot{token}/sendPhoto", content).GetAwaiter().GetResult();
            if (response.IsSuccessStatusCode) log.Info("Telegram screenshot sent.");
            else log.Warn("Telegram rejected the screenshot: " + response.StatusCode);
        }
        catch (Exception error)
        {
            log.Warn("Telegram screenshot failed: " + error.Message);
        }
    }
}
