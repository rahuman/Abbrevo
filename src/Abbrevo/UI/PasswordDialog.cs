namespace Abbrevo.UI;

/// <summary>Asks for the master password (unlock) or a new one (set, typed twice).</summary>
internal sealed class PasswordDialog : Form
{
    public const int MinLength = 8;
    private readonly InputBox _pw = new(placeholder: "Master password");
    private readonly InputBox _again = new(placeholder: "Type it again");
    private readonly Label _error = Theme.Note("", 380);
    private readonly bool _set;

    public string Password => _pw.Text;
    /// <summary>The person chose "Start fresh" on the unlock screen.</summary>
    public bool StartFresh { get; private set; }

    public PasswordDialog(string heading, string message, bool set, bool wrong = false, bool offerStartFresh = false)
    {
        _set = set;
        Text = AppInfo.Name;
        Icon = AppIcon.Create(false, 32);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        TopMost = true;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Theme.ApplyWindow(this);
        Padding = new Padding(12);

        _pw.Box.UseSystemPasswordChar = _again.Box.UseSystemPasswordChar = true;
        _pw.Width = _again.Width = LogicalToDeviceUnits(380);
        _error.ForeColor = Theme.Danger;
        if (wrong) _error.Text = "That password isn't right. Try again.";

        var card = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 16, 20, 16) };
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill, BackColor = Theme.Card };
        f.Controls.Add(Theme.Heading(heading));
        f.Controls.Add(Theme.Note(message, 380));
        f.Controls.Add(_pw);
        if (set) f.Controls.Add(_again);
        f.Controls.Add(_error);

        var ok = new PillButton(set ? "Set password" : "Unlock", ButtonKind.Primary);
        var cancel = new PillButton("Cancel");
        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, BackColor = Theme.Card, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        if (offerStartFresh)
        {
            var fresh = new PillButton("Forgot it…", ButtonKind.Plain);
            fresh.Click += (_, _) =>
            {
                if (MessageBox.Show(this,
                        "A master password can't be recovered: not by Abbrevo and not by anyone else.\n\n" +
                        "Start fresh with an empty snippet list? Your locked file is kept (renamed), so you can open it later if you remember the password.",
                        AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                StartFresh = true;
                DialogResult = DialogResult.Cancel;
            };
            buttons.Controls.Add(fresh);
        }
        f.Controls.Add(buttons);
        card.Controls.Add(f);
        Controls.Add(card);
        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (_, _) => { Activate(); _pw.Box.Focus(); };
    }

    private void Submit()
    {
        if (_set)
        {
            if (_pw.Text.Length < MinLength) { _error.Text = $"Use at least {MinLength} characters. A short sentence is easy to remember and hard to guess."; return; }
            if (_pw.Text != _again.Text) { _error.Text = "The two passwords don't match."; return; }
        }
        else if (_pw.Text.Length == 0) return;
        DialogResult = DialogResult.OK;
    }

    /// <summary>Asks for a new password. Null = cancelled.</summary>
    public static string? AskNew(IWin32Window? owner, string heading)
    {
        using var d = new PasswordDialog(heading,
            "You'll type this each time Abbrevo starts. It also lets you open your snippets and backups on another PC. " +
            "If you forget it, nobody can recover your snippets, so keep it somewhere safe.", set: true);
        return d.ShowDialog(owner) == DialogResult.OK ? d.Password : null;
    }

    /// <summary>Asks for the current password and checks it. False = cancelled.</summary>
    public static bool Confirm(IWin32Window? owner, string why, Func<string, bool> check)
    {
        bool wrong = false;
        for (int i = 0; i < 5; i++)
        {
            using var d = new PasswordDialog("Enter your master password", why, set: false, wrong);
            if (d.ShowDialog(owner) != DialogResult.OK) return false;
            if (check(d.Password)) return true;
            wrong = true;
        }
        return false;
    }
}
