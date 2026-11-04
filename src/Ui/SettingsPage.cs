using System.Net.Http;
using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>Connection, timing, language and notification settings.</summary>
public sealed class SettingsPage : UserControl
{
    public readonly TextBox Adb = new();
    public readonly TextBox Device = new();
    public readonly TextBox TelegramToken = new() { UseSystemPasswordChar = true };
    public readonly TextBox TelegramChat = new();
    public readonly NumericUpDown Delay = new() { Minimum = 0, Maximum = 5000, Increment = 50, Value = 100 };
    public readonly NumericUpDown Retries = new() { Minimum = 1, Maximum = 50, Value = 5 };
    public readonly NumericUpDown AdbRestartMinutes = new() { Minimum = 15, Maximum = 1440, Increment = 15, Value = 90 };
    public readonly NumericUpDown MaxRate = new() { Minimum = 0, Maximum = 100_000, Increment = 100, Value = 4200, ThousandsSeparator = true };
    public readonly ComboBox Language = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    public event Action? SaveRequested;
    public event Action<string>? LanguageChanged;
    public event Action? DetectRequested;
    readonly Label detectNote = new() { AutoSize = false, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(24, 0, 24, 6) };

    public SettingsPage()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        Padding = new Padding(22, 18, 24, 18);
        var header = PageHeader.Build(T("Settings"), T("Emulator connection, timing and notifications."));

        var connection = Forms.SettingsTable(4);
        Forms.AddSetting(connection, T("ADB path"), Adb, 0, 0, 3);
        Forms.AddSetting(connection, T("Device"), Device, 0, 1, 1);
        var detect = new RoundedButton { Text = T("Detect emulator"), Width = Chinese ? 120 : 130, Height = 30, Margin = new Padding(0, 3, 0, 3), Anchor = AnchorStyles.Left };
        detect.Click += (_, _) => DetectRequested?.Invoke();
        connection.Controls.Add(detect, 3, 1);
        Forms.AddSetting(connection, T("Telegram chat ID"), TelegramChat, 0, 2, 1);
        Forms.AddSetting(connection, T("Telegram bot token"), TelegramToken, 0, 3, 3);
        detectNote.Text = T("Detect emulator finds MuMu, LDPlayer, BlueStacks, Nox or MEmu and fills the two fields; start the emulator first.");
        var connectionCard = Forms.Card(T("CONNECTION"), connection, detectNote);
        var connectionRow = new Panel { Dock = DockStyle.Top, Height = 234, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        connectionCard.Dock = DockStyle.Fill;
        connectionRow.Controls.Add(connectionCard);

        var timing = Forms.SettingsTable(2);
        Forms.AddSetting(timing, T("Transition delay (ms)"), Delay, 0, 0, 1);
        Forms.AddSetting(timing, T("Unknown retries"), Retries, 2, 0, 1);
        Forms.AddSetting(timing, T("ADB restart (min)"), AdbRestartMinutes, 0, 1, 1);
        Forms.AddSetting(timing, T("Max stones / hour"), MaxRate, 2, 1, 1);
        var timingHint = new Label { Text = T("Max stones / hour paces the loop (0 = as fast as the game allows). Transition delay is the minimum wait after every tap before the screen is read."), AutoSize = false, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(24, 0, 24, 6) };
        var timingCard = Forms.Card(T("TIMING"), timing, timingHint);
        var timingRow = new Panel { Dock = DockStyle.Top, Height = 164, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        timingCard.Dock = DockStyle.Fill;
        timingRow.Controls.Add(timingCard);

        Language.Items.AddRange(new object[] { "English", "中文" });
        var language = Forms.SettingsTable(1);
        Forms.AddSetting(language, T("Language"), Language, 0, 0, 1);
        var languageHint = new Label { Text = T("The language changes after the app restarts."), AutoSize = false, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(24, 0, 24, 6) };
        var languageCard = Forms.Card(T("LANGUAGE"), language, languageHint);
        var languageRow = new Panel { Dock = DockStyle.Top, Height = 124, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        languageCard.Dock = DockStyle.Fill;
        languageRow.Controls.Add(languageCard);
        Language.SelectedIndexChanged += (_, _) => LanguageChanged?.Invoke(Language.SelectedIndex == 1 ? "zh" : "en");

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 14, 0, 0), BackColor = Color.Transparent };
        var save = new RoundedButton { Text = T("Save settings"), Width = 120, Height = 34, Margin = new Padding(0, 0, 8, 0) };
        save.Click += (_, _) => SaveRequested?.Invoke();
        var test = new RoundedButton { Text = T("Test Telegram"), Width = 120, Height = 34 };
        test.Click += async (_, _) => await TestTelegram();
        actions.Controls.AddRange(new Control[] { save, test });

        Controls.Add(actions);
        Controls.Add(languageRow);
        Controls.Add(timingRow);
        Controls.Add(connectionRow);
        Controls.Add(header);
    }

    public void ShowDetection(string note) => detectNote.Text = note;

    bool applying;

    public void Apply(Settings settings)
    {
        applying = true;
        Adb.Text = settings.Adb;
        Device.Text = settings.Device;
        TelegramToken.Text = settings.TelegramToken;
        TelegramChat.Text = settings.TelegramChat;
        Delay.Value = Math.Clamp(settings.Delay, (int)Delay.Minimum, (int)Delay.Maximum);
        Retries.Value = Math.Clamp(settings.Retries, (int)Retries.Minimum, (int)Retries.Maximum);
        AdbRestartMinutes.Value = Math.Clamp(settings.AdbRestartMinutes, (int)AdbRestartMinutes.Minimum, (int)AdbRestartMinutes.Maximum);
        MaxRate.Value = Math.Clamp(settings.MaxRate, (int)MaxRate.Minimum, (int)MaxRate.Maximum);
        Language.SelectedIndex = settings.Language == "zh" ? 1 : 0;
        applying = false;
    }

    public bool IsApplying => applying;

    public void Collect(Settings settings)
    {
        settings.Adb = Adb.Text;
        settings.Device = Device.Text;
        settings.TelegramToken = TelegramToken.Text;
        settings.TelegramChat = TelegramChat.Text;
        settings.Delay = (int)Delay.Value;
        settings.Retries = (int)Retries.Value;
        settings.AdbRestartMinutes = (int)AdbRestartMinutes.Value;
        settings.MaxRate = (int)MaxRate.Value;
        settings.Language = Language.SelectedIndex == 1 ? "zh" : "en";
    }

    async Task TestTelegram()
    {
        if (string.IsNullOrWhiteSpace(TelegramToken.Text) || string.IsNullOrWhiteSpace(TelegramChat.Text))
        {
            MessageBox.Show(T("Enter the Telegram bot token and chat ID first."), T("Telegram"));
            return;
        }
        try
        {
            using var client = new HttpClient();
            using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["chat_id"] = TelegramChat.Text, ["text"] = "Kingshot Pet Controller test notification." });
            using var response = await client.PostAsync($"https://api.telegram.org/bot{TelegramToken.Text}/sendMessage", content);
            MessageBox.Show(response.IsSuccessStatusCode ? T("Test message sent successfully.") : T("Telegram rejected the request: ") + await response.Content.ReadAsStringAsync(), T("Telegram"));
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, T("Telegram error"));
        }
    }
}
