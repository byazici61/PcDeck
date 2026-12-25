using System.Drawing;

namespace PcDeck;

/// <summary>
/// Doğru PIN girildikten sonra bilgisayarda gösterilen "izin ver / reddet" penceresi.
/// 60 saniye içinde yanıt verilmezse istek reddedilir.
/// </summary>
static class PairingApproval
{
    const int TimeoutSeconds = 60;

    public static bool Ask(string deviceName, string ip)
    {
        using var form = new Form
        {
            Text = "PcDeck: yeni cihaz eşleşmesi",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = true,
            TopMost = true,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16),
            Font = new Font("Segoe UI", 10f),
        };

        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(440, 0),
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Text = "Bir telefon bu bilgisayara bağlanmak istiyor.",
        });
        layout.Controls.Add(new Label
        {
            AutoSize = true,
            MaximumSize = new Size(440, 0),
            Margin = new Padding(0, 10, 0, 0),
            Text = $"Cihaz: {deviceName}\nAdres: {ip}\n\n" +
                   "İzin verirseniz bu cihaz programları açabilir, tuş gönderebilir ve sesi yönetebilir.\n" +
                   "Bu isteği siz başlatmadıysanız Reddet'e basın.",
        });
        var countdown = new Label { AutoSize = true, Margin = new Padding(0, 10, 0, 0), ForeColor = SystemColors.GrayText };
        layout.Controls.Add(countdown);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 14, 0, 0),
        };
        var deny = new Button { Text = "Reddet", DialogResult = DialogResult.No, AutoSize = true, Padding = new Padding(10, 3, 10, 3) };
        var allow = new Button { Text = "İzin ver", DialogResult = DialogResult.Yes, AutoSize = true, Padding = new Padding(10, 3, 10, 3) };
        buttons.Controls.Add(deny);
        buttons.Controls.Add(allow);
        layout.Controls.Add(buttons);
        form.Controls.Add(layout);

        // Yanlışlıkla Enter'a basılıp onaylanmasın: varsayılan düğme "Reddet".
        form.AcceptButton = deny;
        form.CancelButton = deny;

        // Pencere aniden açıldığında (ör. oyun sırasında) yanlışlıkla tıklanıp onaylanmasın:
        // "İzin ver" ilk birkaç saniye kapalı kalır.
        const int armSeconds = 3;
        allow.Enabled = false;
        allow.Text = $"İzin ver ({armSeconds})";

        var left = TimeoutSeconds;
        countdown.Text = $"{left} sn içinde yanıt verilmezse reddedilecek.";
        using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) =>
        {
            left--;
            var armIn = armSeconds - (TimeoutSeconds - left);
            allow.Enabled = armIn <= 0;
            allow.Text = armIn > 0 ? $"İzin ver ({armIn})" : "İzin ver";
            countdown.Text = $"{left} sn içinde yanıt verilmezse reddedilecek.";
            if (left <= 0) { form.DialogResult = DialogResult.No; form.Close(); }
        };
        form.Shown += (_, _) => { form.Activate(); deny.Focus(); timer.Start(); };

        return form.ShowDialog() == DialogResult.Yes;
    }
}
