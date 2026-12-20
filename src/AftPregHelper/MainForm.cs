using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.Text.Json;

namespace AftPregHelper;

public sealed class MainForm : Form
{
    private readonly TextBox siteBox = new();
    private readonly TextBox emailBox = new();
    private readonly TextBox passwordBox = new();
    private readonly TextBox codeBox = new();
    private readonly Label statusLabel = new();
    private readonly WebView2 browser = new();
    private bool fillAfterNextNavigation;
    private bool browserReady;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MainForm()
    {
        Text = "AftPreg — Помощник регистрации";
        Width = 1180;
        Height = 820;
        MinimumSize = new Size(850, 620);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);

        var header = BuildHeader();
        header.Dock = DockStyle.Top;
        header.Height = 205;
        Controls.Add(browser);
        Controls.Add(header);
        browser.Dock = DockStyle.Fill;
        browser.DefaultBackgroundColor = Color.White;

        Load += async (_, _) => await InitializeBrowserAsync();
        FormClosing += (_, _) => passwordBox.Clear();
    }

    private Panel BuildHeader()
    {
        var panel = new Panel { BackColor = Color.FromArgb(245, 247, 250), Padding = new Padding(12) };

        var siteLabel = MakeLabel("Адрес сайта", 12, 8);
        siteBox.SetBounds(12, 30, 500, 30);
        siteBox.Text = "https://";
        siteBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var startButton = MakeButton("Начать регистрацию", 525, 28, 180, 34);
        startButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        startButton.Click += async (_, _) => await StartRegistrationAsync();

        var emailLabel = MakeLabel("Электронная почта", 12, 66);
        emailBox.SetBounds(12, 87, 245, 30);
        emailBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;

        var passwordLabel = MakeLabel("Пароль", 270, 66);
        passwordBox.SetBounds(270, 87, 245, 30);
        passwordBox.UseSystemPasswordChar = true;
        passwordBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;

        var fillButton = MakeButton("Заполнить поля", 525, 85, 180, 34);
        fillButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        fillButton.Click += async (_, _) => await FillCredentialsAsync();

        var codeLabel = MakeLabel("Код из письма (введите вручную)", 12, 124);
        codeBox.SetBounds(12, 145, 245, 30);
        codeBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;

        var fillCodeButton = MakeButton("Вставить код", 270, 143, 112, 34);
        fillCodeButton.Click += async (_, _) => await FillVerificationCodeAsync();

        var receivedButton = MakeButton("Письмо пришло", 390, 143, 125, 34);
        receivedButton.Click += (_, _) => SetStatus("Подтверждение почты: введите код из своего письма.", Color.DarkOrange);

        var successButton = MakeButton("Отметить успех", 525, 143, 120, 34);
        successButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        successButton.Click += (_, _) => SaveResult("Успех");

        var errorButton = MakeButton("Записать ошибку", 652, 143, 120, 34);
        errorButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        errorButton.Click += (_, _) => SaveResult("Ошибка");

        var historyButton = MakeButton("История", 779, 143, 90, 34);
        historyButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        historyButton.Click += (_, _) => OpenHistoryFolder();

        statusLabel.SetBounds(12, 180, 900, 20);
        statusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        statusLabel.Text = "Ожидание: укажите сайт, email и пароль.";
        statusLabel.ForeColor = Color.DimGray;
        statusLabel.AutoEllipsis = true;

        panel.Controls.AddRange([
            siteLabel, siteBox, startButton,
            emailLabel, emailBox, passwordLabel, passwordBox, fillButton,
            codeLabel, codeBox, fillCodeButton, receivedButton, successButton, errorButton, historyButton,
            statusLabel
        ]);
        return panel;
    }

    private static Label MakeLabel(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        Location = new Point(x, y),
        ForeColor = Color.FromArgb(45, 55, 70)
    };

    private static Button MakeButton(string text, int x, int y, int width, int height) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(width, height),
        FlatStyle = FlatStyle.System,
        Cursor = Cursors.Hand
    };

    private async Task InitializeBrowserAsync()
    {
        try
        {
            await browser.EnsureCoreWebView2Async();
            browserReady = true;
            browser.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
            browser.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
            browser.CoreWebView2.NavigationCompleted += async (_, e) =>
            {
                if (!e.IsSuccess)
                {
                    fillAfterNextNavigation = false;
                    SetStatus($"Ошибка загрузки страницы: {e.WebErrorStatus}", Color.Firebrick);
                    return;
                }

                if (browser.Source is not null)
                    siteBox.Text = browser.Source.ToString();

                if (fillAfterNextNavigation)
                {
                    fillAfterNextNavigation = false;
                    await FillCredentialsAsync();
                }
            };
            SetStatus("Ожидание: введите адрес сайта и данные.", Color.DimGray);
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось запустить встроенный браузер. Проверьте Microsoft Edge WebView2 Runtime.", Color.Firebrick);
            MessageBox.Show(this, ex.Message, "Ошибка WebView2", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task StartRegistrationAsync()
    {
        if (!browserReady)
        {
            SetStatus("Встроенный браузер ещё не готов.", Color.Firebrick);
            return;
        }

        if (!Uri.TryCreate(siteBox.Text.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            MessageBox.Show(this, "Укажите полный HTTPS-адрес сайта. HTTP разрешён только для localhost.", "Проверьте адрес", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(emailBox.Text) || !emailBox.Text.Contains('@'))
        {
            SetStatus("Ошибка: укажите корректный email.", Color.Firebrick);
            return;
        }
        if (string.IsNullOrEmpty(passwordBox.Text))
        {
            SetStatus("Ошибка: введите пароль.", Color.Firebrick);
            return;
        }

        fillAfterNextNavigation = true;
        SetStatus("Ожидание: открываю страницу регистрации…", Color.DarkOrange);
        browser.CoreWebView2.Navigate(uri.ToString());
        await Task.CompletedTask;
    }

    private async Task FillCredentialsAsync()
    {
        if (!browserReady || string.IsNullOrWhiteSpace(emailBox.Text) || string.IsNullOrEmpty(passwordBox.Text))
        {
            SetStatus("Ошибка: сначала укажите email и пароль.", Color.Firebrick);
            return;
        }

        try
        {
            SetStatus("Регистрация: ищу поля email и пароля…", Color.DarkOrange);
            var emailJson = JsonSerializer.Serialize(emailBox.Text.Trim());
            var passwordJson = JsonSerializer.Serialize(passwordBox.Text);
            var script = $$"""
                (() => {
                  const emailValue = {{emailJson}};
                  const passwordValue = {{passwordJson}};
                  const visible = e => !!(e.offsetWidth || e.offsetHeight || e.getClientRects().length) && !e.disabled;
                  const inputs = [...document.querySelectorAll('input')].filter(e => visible(e) && e.type !== 'hidden');
                  const emailField = inputs.find(e => e.type?.toLowerCase() === 'email')
                    || inputs.find(e => (e.autocomplete || '').toLowerCase() === 'email')
                    || inputs.find(e => /email|e-mail/i.test([e.name, e.id, e.placeholder, e.getAttribute('aria-label')].join(' ')));
                  const passwordFields = inputs.filter(e => (e.type || '').toLowerCase() === 'password').slice(0, 2);
                  const setValue = (el, value) => {
                    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set;
                    if (setter) setter.call(el, value); else el.value = value;
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                    el.dispatchEvent(new Event('change', { bubbles: true }));
                  };
                  if (emailField) setValue(emailField, emailValue);
                  passwordFields.forEach(el => setValue(el, passwordValue));
                  return JSON.stringify({ email: !!emailField, password: passwordFields.length > 0, passwordFields: passwordFields.length });
                })();
                """;

            var result = await ExecuteJsonScriptAsync(script);
            var hasEmail = result.TryGetProperty("email", out var emailOk) && emailOk.GetBoolean();
            var hasPassword = result.TryGetProperty("password", out var passwordOk) && passwordOk.GetBoolean();
            if (hasEmail && hasPassword)
                SetStatus("Поля заполнены. Проверьте адрес и данные, затем отправьте форму самостоятельно.", Color.DarkGreen);
            else if (hasEmail || hasPassword)
                SetStatus("Часть полей найдена. Проверьте страницу и заполните недостающие данные вручную.", Color.DarkOrange);
            else
                SetStatus("Поля не найдены: возможно, сайт использует нестандартную форму или iframe.", Color.Firebrick);
        }
        catch (Exception ex)
        {
            SetStatus("Ошибка заполнения: " + ex.Message, Color.Firebrick);
        }
    }

    private async Task FillVerificationCodeAsync()
    {
        if (!browserReady || string.IsNullOrWhiteSpace(codeBox.Text))
        {
            SetStatus("Введите код из письма.", Color.DarkOrange);
            return;
        }

        try
        {
            var codeJson = JsonSerializer.Serialize(codeBox.Text.Trim());
            var script = $$"""
                (() => {
                  const code = {{codeJson}};
                  const visible = e => !!(e.offsetWidth || e.offsetHeight || e.getClientRects().length) && !e.disabled;
                  const inputs = [...document.querySelectorAll('input')].filter(e => visible(e) && e.type !== 'hidden');
                  const score = e => {
                    const s = [e.autocomplete, e.name, e.id, e.placeholder, e.getAttribute('aria-label')].join(' ').toLowerCase();
                    if ((e.autocomplete || '').toLowerCase() === 'one-time-code') return 5;
                    if (/otp|verification|verify|security.?code|email.?code|confirmation.?code/.test(s)) return 4;
                    return 0;
                  };
                  const matches = inputs.filter(e => score(e) > 0).sort((a,b) => score(b)-score(a));
                  const setValue = (el, value) => {
                    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set;
                    if (setter) setter.call(el, value); else el.value = value;
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                    el.dispatchEvent(new Event('change', { bubbles: true }));
                  };
                  if (matches.length > 1 && matches.every(e => e.maxLength === 1) && code.length === matches.length) {
                    matches.forEach((el, i) => setValue(el, code[i]));
                    return JSON.stringify({ filled: true, count: matches.length });
                  }
                  if (matches.length) {
                    setValue(matches[0], code);
                    return JSON.stringify({ filled: true, count: 1 });
                  }
                  return JSON.stringify({ filled: false, count: 0 });
                })();
                """;

            var result = await ExecuteJsonScriptAsync(script);
            var filled = result.TryGetProperty("filled", out var value) && value.GetBoolean();
            SetStatus(filled
                ? "Код вставлен. Завершите подтверждение на сайте вручную."
                : "Поле кода не найдено. Вставьте код в нужное поле вручную.",
                filled ? Color.DarkGreen : Color.DarkOrange);
        }
        catch (Exception ex)
        {
            SetStatus("Ошибка вставки кода: " + ex.Message, Color.Firebrick);
        }
    }

    private async Task<JsonElement> ExecuteJsonScriptAsync(string script)
    {
        var raw = await browser.CoreWebView2.ExecuteScriptAsync(script);
        using var outer = JsonDocument.Parse(raw);
        var jsonText = outer.RootElement.ValueKind == JsonValueKind.String
            ? outer.RootElement.GetString()
            : raw;
        using var parsed = JsonDocument.Parse(jsonText ?? "{}");
        return parsed.RootElement.Clone();
    }

    private void SaveResult(string result)
    {
        var email = emailBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || browser.Source is null)
        {
            SetStatus("Нечего сохранять: сначала откройте страницу и укажите email.", Color.Firebrick);
            return;
        }

        try
        {
            var folder = GetDataFolder();
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "history.json");
            var entries = File.Exists(path)
                ? JsonSerializer.Deserialize<List<RegistrationEntry>>(File.ReadAllText(path)) ?? []
                : [];
            entries.Add(new RegistrationEntry(email, browser.Source.ToString(), DateTimeOffset.Now, result));
            File.WriteAllText(path, JsonSerializer.Serialize(entries, JsonOptions));
            SetStatus($"Результат «{result}» сохранён локально. Пароль в историю не записывается.", result == "Успех" ? Color.DarkGreen : Color.Firebrick);
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось сохранить историю: " + ex.Message, Color.Firebrick);
        }
    }

    private void OpenHistoryFolder()
    {
        try
        {
            var folder = GetDataFolder();
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось открыть папку: " + ex.Message, Color.Firebrick);
        }
    }

    private static string GetDataFolder() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AftPregHelper");

    private void SetStatus(string text, Color color)
    {
        if (statusLabel.InvokeRequired)
        {
            statusLabel.Invoke((Action)(() => SetStatus(text, color)));
            return;
        }
        statusLabel.Text = text;
        statusLabel.ForeColor = color;
    }

    private sealed record RegistrationEntry(string Email, string Site, DateTimeOffset Date, string Result);
}