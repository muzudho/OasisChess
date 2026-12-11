using System.Windows.Forms;
using System.Drawing;

namespace OasisChess;

static class MatchSetup
{
    public static MatchSettings? Show(List<EngineSpec> engines, string? capture = null)
    {
        using var form = new Form { Text = "チェスローカルマッチ | Game Oasis", ClientSize = new Size(680, 400), StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
            Font = new Font("Yu Gothic UI", 11), BackColor = Color.FromArgb(240, 234, 220) };
        void Label(string text, int y) => form.Controls.Add(new Label { Text = text, Left = 24, Top = y, Width = 620, Height = 28 });
        Label("チェスローカルマッチ", 18);
        Label("白番", 62); Label("黒番", 132);
        var white = new ComboBox { Left = 24, Top = 92, Width = 540, DropDownStyle = ComboBoxStyle.DropDownList };
        var black = new ComboBox { Left = 24, Top = 162, Width = 540, DropDownStyle = ComboBoxStyle.DropDownList };
        void Refresh(ComboBox combo, int selected) { combo.Items.Clear(); combo.Items.Add("あなた（人間）"); foreach (var e in engines) combo.Items.Add(e); combo.SelectedIndex = Math.Clamp(selected, 0, engines.Count); }
        Refresh(white, 0); Refresh(black, engines.Count > 0 ? 1 : 0);
        form.Controls.AddRange([white, black]);
        var browse = new Button { Text = "EXE追加", Left = 572, Top = 122, Width = 90, Height = 38 };
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "UCI エンジン|*.exe;*.dll", Title = "UCI エンジンを選択" };
            if (dialog.ShowDialog(form) != DialogResult.OK) return;
            engines.Add(new EngineSpec(Path.GetFileNameWithoutExtension(dialog.FileName), dialog.FileName));
            int w = white.SelectedIndex; Refresh(white, w); Refresh(black, engines.Count);
        };
        form.Controls.Add(browse);
        Label("エンジンの思考時間（秒／手）        最大手数（白黒それぞれの着手を1手）", 220);
        var seconds = new NumericUpDown { Left = 24, Top = 252, Width = 160, Minimum = .1m, Maximum = 600, DecimalPlaces = 1, Increment = .1m, Value = 1 };
        var plies = new NumericUpDown { Left = 290, Top = 252, Width = 160, Minimum = 2, Maximum = 10000, Value = 512 };
        form.Controls.AddRange([seconds, plies]);
        Label("同じエンジンを両側に選ぶと、別々のプロセスで自己対局します。", 300);
        var start = new Button { Text = "対局をはじめる", Left = 420, Top = 348, Width = 230, Height = 36 };
        start.Click += (_, _) =>
        {
            if (white.SelectedIndex == 0 && black.SelectedIndex == 0) { MessageBox.Show(form, "一方以上のエンジンを選んでください。"); return; }
            form.DialogResult = DialogResult.OK;
        };
        form.Controls.Add(start); form.AcceptButton = start;
        if(capture is not null) form.Shown += (_,_) =>
        {
            using var bitmap = new Bitmap(form.Width,form.Height);
            form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));
            bitmap.Save(Path.GetFullPath(capture),System.Drawing.Imaging.ImageFormat.Png);
            form.DialogResult = DialogResult.Cancel;
        };
        return form.ShowDialog() == DialogResult.OK ? new MatchSettings(white.SelectedItem as EngineSpec, black.SelectedItem as EngineSpec, (int)(seconds.Value * 1000), (int)plies.Value) : null;
    }
}
