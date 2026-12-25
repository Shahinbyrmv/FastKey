// FastKey - basit, çevrimdışı kopyala/yapıştır defteri.
// Not: Windows'taki yerleşik csc.exe (C# 5) ile derlenir; bu yüzden yeni C# sözdizimi kullanılmaz.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("FastKey")]
[assembly: AssemblyDescription("Başlıklar altında metin saklayıp tek tıkla kopyalamaya yarayan küçük uygulama")]
[assembly: AssemblyProduct("FastKey")]
[assembly: AssemblyCompany("FastKey")]
[assembly: AssemblyCopyright("Kişisel kullanım")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace FastKey
{
    [DataContract]
    class Item
    {
        [DataMember] public string Text;

        public bool Revealed; // göz ikonuyla açıldı mı (kaydedilmez)
    }

    [DataContract]
    class Category
    {
        [DataMember] public string Title;
        [DataMember] public List<Item> Items;

        // Ekran durumu (dosyaya kaydedilmez, açılışta hepsi kapalı gelir)
        public bool Expanded;
        public bool Editing;
        public bool Adding;
        public TextBox TitleBox;
        public List<TextBox> ItemBoxes;
        public string DraftTitle;
        public List<string> DraftItems;
    }

    static class Storage
    {
        static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static readonly string Dir = Path.Combine(AppData, "FastKey");
        static readonly string FilePath = Path.Combine(Dir, "veriler.dat");
        // Eski adıyla (Kopyala Hafıza) kaydedilmiş veriler ilk açılışta buraya taşınır
        static readonly string OldFilePath = Path.Combine(Path.Combine(AppData, "KopyalaHafiza"), "veriler.dat");
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("KopyalaHafiza.v1");

        // Veriler Windows'un kendi şifrelemesiyle (DPAPI) saklanır:
        // dosyayı yalnızca bu bilgisayardaki bu Windows kullanıcısı açabilir.
        public static List<Category> Load()
        {
            if (!File.Exists(FilePath) && File.Exists(OldFilePath))
            {
                try { Directory.CreateDirectory(Dir); File.Copy(OldFilePath, FilePath); } catch { }
            }
            if (!File.Exists(FilePath)) return new List<Category>();
            try
            {
                byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
                var ser = new DataContractJsonSerializer(typeof(List<Category>));
                List<Category> data;
                using (var ms = new MemoryStream(raw)) data = (List<Category>)ser.ReadObject(ms);
                if (data == null) data = new List<Category>();
                foreach (var c in data)
                {
                    if (c.Items == null) c.Items = new List<Item>();
                    if (c.Title == null) c.Title = "";
                }
                return data;
            }
            catch (Exception ex)
            {
                string backup = FilePath + ".bozuk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Move(FilePath, backup); } catch { }
                MessageBox.Show("Kayıtlı veriler okunamadı, boş bir liste ile başlanıyor.\n\nEski dosya şuraya yedeklendi:\n"
                    + backup + "\n\nHata: " + ex.Message, "FastKey", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return new List<Category>();
            }
        }

        public static void Save(List<Category> data)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var ser = new DataContractJsonSerializer(typeof(List<Category>));
                byte[] raw;
                using (var ms = new MemoryStream())
                {
                    ser.WriteObject(ms, data);
                    raw = ms.ToArray();
                }
                byte[] enc = ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser);
                string tmp = FilePath + ".tmp";
                File.WriteAllBytes(tmp, enc);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Kaydedilemedi: " + ex.Message, "FastKey", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    class MainForm : Form
    {
        // Koyu tema renkleri
        static readonly Color BgColor = Color.FromArgb(17, 17, 19);
        static readonly Color CardColor = Color.FromArgb(28, 28, 31);
        static readonly Color HeaderColor = Color.FromArgb(40, 40, 45);
        static readonly Color FieldColor = Color.FromArgb(20, 20, 22);
        static readonly Color TextColor = Color.FromArgb(226, 228, 232);
        static readonly Color Green = Color.FromArgb(22, 84, 50);
        static readonly Color CopiedGreen = Color.FromArgb(25, 120, 65);
        static readonly Color Blue = Color.FromArgb(32, 56, 100);
        static readonly Color Red = Color.FromArgb(110, 28, 28);
        static readonly Color IconBtnColor = Color.FromArgb(48, 48, 54);

        // Segoe MDL2 Assets ikonları (Windows 10/11'de hazır gelir)
        const string IconFontName = "Segoe MDL2 Assets";
        const string CopyGlyph = "";
        const string EyeGlyph = "";
        const string HideGlyph = "";
        const string CheckGlyph = "";
        const string DeleteGlyph = "";

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        readonly List<Category> data;
        readonly FlowLayoutPanel list;
        readonly ToolTip tips = new ToolTip();
        readonly float scale = 1f;
        readonly Font iconFont;
        readonly bool hasIcons;
        bool addingCategory;
        Control focusAfterRender;

        public MainForm()
        {
            Text = "FastKey";
            Font = new Font("Segoe UI", 10f);
            BackColor = BgColor;
            ForeColor = TextColor;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            try
            {
                using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream("FastKey.ico"))
                    if (st != null) Icon = new Icon(st);
            }
            catch { }

            iconFont = new Font(IconFontName, 11f);
            hasIcons = iconFont.Name == IconFontName;

            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            ClientSize = new Size(S(560), S(200));
            MinimumSize = new Size(S(380), 0);

            list = new FlowLayoutPanel();
            list.Dock = DockStyle.Fill;
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            list.AutoScroll = true;
            list.BackColor = BgColor;
            list.Padding = new Padding(S(12));
            list.Resize += delegate { FitWidths(); };
            list.HandleCreated += delegate
            {
                try { SetWindowTheme(list.Handle, "DarkMode_Explorer", null); } catch { } // koyu kaydırma çubuğu
            };
            Controls.Add(list);

            data = Storage.Load();
            Render();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                // Koyu başlık çubuğu (Windows 10 20H1+ / Windows 11)
                int on = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref on, 4);
            }
            catch { }
        }

        int S(int px) { return (int)Math.Round(px * scale); }

        void SaveData() { Storage.Save(data); }

        // ---------- Durum ----------

        // Aynı anda yalnızca bir başlık açık olabilir
        void OpenOnly(Category cat)
        {
            foreach (Category c in data)
            {
                if (c == cat) continue;
                Collapse(c);
                c.Editing = false;
                c.DraftTitle = null;
                c.DraftItems = null;
            }
            cat.Expanded = true;
        }

        void Collapse(Category cat)
        {
            cat.Expanded = false;
            cat.Adding = false;
            foreach (Item it in cat.Items) it.Revealed = false;
        }

        // ---------- Çizim ----------

        void Render()
        {
            Point scroll = list.AutoScrollPosition;
            // Güncelleme modundaki başlıkların kaydedilmemiş yazılarını yeniden çizimde koru
            foreach (Category cat in data)
            {
                if (!cat.Editing || cat.TitleBox == null || cat.TitleBox.IsDisposed) continue;
                cat.DraftTitle = cat.TitleBox.Text;
                cat.DraftItems = new List<string>();
                foreach (TextBox tb in cat.ItemBoxes) cat.DraftItems.Add(tb.Text);
            }

            list.SuspendLayout();
            while (list.Controls.Count > 0)
            {
                Control c = list.Controls[0];
                list.Controls.RemoveAt(0);
                c.Dispose();
            }
            foreach (Category cat in data) list.Controls.Add(BuildCategory(cat));
            list.Controls.Add(BuildAddCategory());
            ResizeToContent();
            FitWidths();
            list.ResumeLayout(true);
            list.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);

            if (focusAfterRender != null)
            {
                Control f = focusAfterRender;
                focusAfterRender = null;
                list.ScrollControlIntoView(f.Parent ?? f);
                f.Focus();
            }
        }

        // İçeriğin toplam yüksekliği (satır yükseklikleri sabit olduğu için genişlikten bağımsız)
        int ContentHeight()
        {
            int h = list.Padding.Vertical;
            foreach (Control c in list.Controls)
            {
                h += c.Margin.Vertical;
                var card = c as FlowLayoutPanel;
                if (card != null)
                {
                    h += card.Padding.Vertical;
                    foreach (Control r in card.Controls) h += r.Height + r.Margin.Vertical;
                }
                else h += c.Height;
            }
            return h;
        }

        // Pencere yüksekliği içerik kadar olsun; ekrana sığmazsa sınırla ve kaydırma çubuğu çıksın
        void ResizeToContent()
        {
            Rectangle wa = IsHandleCreated ? Screen.FromHandle(Handle).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            int chrome = Height - ClientSize.Height;
            int maxClient = wa.Height - chrome;
            int h = Math.Min(ContentHeight(), maxClient);
            if (ClientSize.Height != h) ClientSize = new Size(ClientSize.Width, h);
            if (IsHandleCreated && Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
        }

        void FitWidths()
        {
            bool needsScroll = ContentHeight() > list.ClientSize.Height;
            int w = list.ClientSize.Width - list.Padding.Horizontal;
            if (needsScroll && !list.VerticalScroll.Visible) w -= SystemInformation.VerticalScrollBarWidth;
            if (w < S(200)) w = S(200);
            list.SuspendLayout();
            foreach (Control c in list.Controls)
            {
                if (c is FlowLayoutPanel)
                {
                    foreach (Control row in c.Controls)
                        row.Width = w - c.Margin.Horizontal - c.Padding.Horizontal - row.Margin.Horizontal;
                }
                else
                {
                    c.Width = w - c.Margin.Horizontal;
                }
            }
            list.ResumeLayout(true);
        }

        Control BuildCategory(Category cat)
        {
            var card = new FlowLayoutPanel();
            card.FlowDirection = FlowDirection.TopDown;
            card.WrapContents = false;
            card.AutoSize = true;
            card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            card.BackColor = CardColor;
            card.Padding = new Padding(S(6));
            card.Margin = new Padding(0, 0, 0, S(8));

            if (cat.Editing) BuildEditing(cat, card);
            else BuildNormal(cat, card);
            return card;
        }

        void BuildNormal(Category cat, FlowLayoutPanel card)
        {
            // Başlık satırı: tıklayınca aç/kapa, en sağda Güncelle
            var header = Btn((cat.Expanded ? "▼   " : "▶   ") + cat.Title, HeaderColor, TextColor, 0, delegate
            {
                if (cat.Expanded) Collapse(cat);
                else OpenOnly(cat);
                Render();
            });
            header.TextAlign = ContentAlignment.MiddleLeft;
            header.Font = new Font(Font, FontStyle.Bold);
            header.Padding = new Padding(S(6), 0, 0, 0);
            var update = Btn("Güncelle", Blue, TextColor, S(96), delegate
            {
                OpenOnly(cat);
                cat.Editing = true;
                cat.Adding = false;
                Render();
            });
            card.Controls.Add(Row(S(42), header, update));

            if (!cat.Expanded) return;

            foreach (Item item in cat.Items)
            {
                Item it = item;
                var tb = Box(it.Text);
                tb.ReadOnly = true;
                tb.PasswordChar = it.Revealed ? '\0' : '*';

                var eye = IconBtn(it.Revealed ? HideGlyph : EyeGlyph, it.Revealed ? "Gizle" : "Göster", IconBtnColor);
                eye.Click += delegate
                {
                    it.Revealed = !it.Revealed;
                    tb.PasswordChar = it.Revealed ? '\0' : '*';
                    SetIcon(eye, it.Revealed ? HideGlyph : EyeGlyph, it.Revealed ? "Gizle" : "Göster");
                };
                var copy = IconBtn(CopyGlyph, "Kopyala", IconBtnColor);
                copy.Click += delegate { CopyText(it.Text, copy); };
                card.Controls.Add(Row(S(38), Field(tb), eye, copy));
            }

            if (cat.Adding)
            {
                var tb = Box("");
                Action saveItem = delegate
                {
                    if (tb.Text.Length == 0) { tb.Focus(); return; }
                    var it = new Item();
                    it.Text = tb.Text;
                    cat.Items.Add(it);
                    cat.Adding = false;
                    SaveData();
                    Render();
                };
                Action cancel = delegate { cat.Adding = false; Render(); };
                OnKeys(tb, saveItem, cancel);
                var save = Btn("İçerik Kaydet", Green, TextColor, S(120), delegate { saveItem(); });
                var cancelBtn = Btn("İptal", HeaderColor, TextColor, S(64), delegate { cancel(); });
                card.Controls.Add(Row(S(38), Field(tb), save, cancelBtn));
                focusAfterRender = tb;
            }
            else
            {
                var add = Btn("+  İçerik Ekle", Green, TextColor, 0, delegate { cat.Adding = true; Render(); });
                add.Height = S(34);
                add.Margin = new Padding(0, S(4), 0, S(2));
                card.Controls.Add(add);
            }
        }

        void BuildEditing(Category cat, FlowLayoutPanel card)
        {
            cat.TitleBox = Box(cat.DraftTitle ?? cat.Title);
            cat.TitleBox.Font = new Font(Font, FontStyle.Bold);
            cat.ItemBoxes = new List<TextBox>();
            var texts = new List<string>();
            if (cat.DraftItems != null) texts.AddRange(cat.DraftItems);
            else foreach (Item item in cat.Items) texts.Add(item.Text);

            var del = Btn("Başlığı Sil", Red, TextColor, S(96), delegate
            {
                var r = MessageBox.Show("\"" + cat.Title + "\" başlığı ve içindeki her şey silinsin mi?",
                    "Silme onayı", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return;
                data.Remove(cat);
                SaveData();
                Render();
            });
            var save = Btn("Kaydet", Green, TextColor, S(96), delegate { SaveEdits(cat); });
            card.Controls.Add(Row(S(42), Field(cat.TitleBox), del, save));

            foreach (string text in texts)
            {
                var tb = Box(text);
                cat.ItemBoxes.Add(tb);
                TableLayoutPanel row = null;
                var remove = IconBtn(DeleteGlyph, "Sil", Red);
                remove.Click += delegate
                {
                    cat.ItemBoxes.Remove(tb);
                    row.Parent.Controls.Remove(row);
                    row.Dispose();
                    ResizeToContent();
                    FitWidths();
                };
                row = Row(S(38), Field(tb), remove);
                OnKeys(tb, delegate { SaveEdits(cat); }, delegate { CancelEdits(cat); });
                card.Controls.Add(row);
            }
            OnKeys(cat.TitleBox, delegate { SaveEdits(cat); }, delegate { CancelEdits(cat); });

            var cancel = Btn("Vazgeç (değişiklikleri kaydetme)", HeaderColor, TextColor, 0, delegate { CancelEdits(cat); });
            cancel.Height = S(32);
            cancel.Margin = new Padding(0, S(4), 0, S(2));
            card.Controls.Add(cancel);
            focusAfterRender = cat.TitleBox;
        }

        void SaveEdits(Category cat)
        {
            string title = cat.TitleBox.Text.Trim();
            if (title.Length == 0) { cat.TitleBox.Focus(); return; }
            cat.Title = title;
            var items = new List<Item>();
            foreach (TextBox tb in cat.ItemBoxes)
            {
                if (tb.Text.Length == 0) continue;
                var it = new Item();
                it.Text = tb.Text;
                items.Add(it);
            }
            cat.Items = items;
            cat.Editing = false;
            cat.DraftTitle = null;
            cat.DraftItems = null;
            SaveData();
            Render();
        }

        void CancelEdits(Category cat)
        {
            cat.Editing = false;
            cat.DraftTitle = null;
            cat.DraftItems = null;
            Render();
        }

        Control BuildAddCategory()
        {
            if (!addingCategory)
            {
                var add = Btn("+  Başlık Ekle", Green, TextColor, 0, delegate { addingCategory = true; Render(); });
                add.Height = S(42);
                add.Font = new Font(Font, FontStyle.Bold);
                add.Margin = new Padding(0, S(4), 0, 0);
                return add;
            }

            var tb = Box("");
            Action saveCat = delegate
            {
                string title = tb.Text.Trim();
                if (title.Length == 0) { tb.Focus(); return; }
                var c = new Category();
                c.Title = title;
                c.Items = new List<Item>();
                data.Add(c);
                OpenOnly(c); // yeni başlık açık gelsin ki hemen "İçerik Ekle" görünsün
                addingCategory = false;
                SaveData();
                Render();
            };
            Action cancel = delegate { addingCategory = false; Render(); };
            OnKeys(tb, saveCat, cancel);
            var save = Btn("Başlığı Kaydet", Green, TextColor, S(124), delegate { saveCat(); });
            var cancelBtn = Btn("İptal", HeaderColor, TextColor, S(64), delegate { cancel(); });
            var row = Row(S(42), Field(tb), save, cancelBtn);
            row.Margin = new Padding(0, S(4), 0, 0);
            focusAfterRender = tb;
            return row;
        }

        // ---------- Yardımcılar ----------

        TableLayoutPanel Row(int height, Control main, params Control[] buttons)
        {
            var t = new TableLayoutPanel();
            t.Height = height;
            t.Margin = new Padding(0, S(2), 0, S(2));
            t.ColumnCount = 1 + buttons.Length;
            t.RowCount = 1;
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            main.Dock = DockStyle.Fill;
            main.Margin = new Padding(S(2));
            t.Controls.Add(main, 0, 0);

            for (int i = 0; i < buttons.Length; i++)
            {
                Control b = buttons[i];
                b.Margin = new Padding(S(6), S(2), S(2), S(2));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, b.Width + b.Margin.Horizontal));
                b.Dock = DockStyle.Fill;
                t.Controls.Add(b, i + 1, 0);
            }
            return t;
        }

        static Color Lighten(Color c, int amount)
        {
            return Color.FromArgb(Math.Min(255, c.R + amount), Math.Min(255, c.G + amount), Math.Min(255, c.B + amount));
        }

        static Color Lerp(Color a, Color b, float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        static void Colorize(Button b, Color c)
        {
            b.BackColor = c;
            b.FlatAppearance.MouseOverBackColor = Lighten(c, 16);
            b.FlatAppearance.MouseDownBackColor = Lighten(c, 28);
        }

        Button Btn(string text, Color back, Color fore, int width, EventHandler click)
        {
            var b = new Button();
            b.Text = text;
            if (width > 0) b.Width = width;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            Colorize(b, back);
            b.ForeColor = fore;
            b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand;
            if (click != null) b.Click += click;
            return b;
        }

        Button IconBtn(string glyph, string tip, Color back)
        {
            var b = Btn("", back, TextColor, S(42), null);
            if (hasIcons) b.Font = iconFont;
            SetIcon(b, glyph, tip);
            return b;
        }

        void SetIcon(Button b, string glyph, string tip)
        {
            b.Text = hasIcons ? glyph : tip;
            if (!hasIcons) b.Font = new Font(Font.FontFamily, 7.5f);
            tips.SetToolTip(b, tip);
        }

        TextBox Box(string text)
        {
            var tb = new TextBox();
            tb.Text = text;
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = FieldColor;
            tb.ForeColor = TextColor;
            return tb;
        }

        // Kenarlıksız TextBox'ı koyu, dikey ortalanmış bir kutunun içine koyar
        Panel Field(TextBox tb)
        {
            var p = new Panel();
            p.BackColor = FieldColor;
            p.Cursor = Cursors.IBeam;
            p.Controls.Add(tb);
            int pad = S(8);
            p.Resize += delegate
            {
                tb.Left = pad;
                tb.Width = Math.Max(10, p.ClientSize.Width - 2 * pad);
                tb.Top = Math.Max(0, (p.ClientSize.Height - tb.Height) / 2);
            };
            p.Click += delegate { tb.Focus(); };
            return p;
        }

        // Enter = kaydet, Esc = iptal
        void OnKeys(TextBox tb, Action enter, Action escape)
        {
            tb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; enter(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; escape(); }
            };
        }

        // Panoya yazar ve geri okuyarak gerçekten kopyalandığını doğrular
        static bool SetClipboard(string text)
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Clipboard.SetText(text, TextDataFormat.UnicodeText);
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText)
                        && Clipboard.GetText(TextDataFormat.UnicodeText) == text)
                        return true;
                }
                catch (ExternalException) { }
                System.Threading.Thread.Sleep(50);
            }
            return false;
        }

        void CopyText(string text, Button btn)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!SetClipboard(text))
            {
                MessageBox.Show("Panoya kopyalanamadı. Pano başka bir program tarafından kullanılıyor olabilir, tekrar deneyin.",
                    "FastKey", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            AnimateCopied(btn);
        }

        // Kopyalanınca buton yumuşakça yeşile döner, tik ikonu gösterir, sonra eski haline döner
        void AnimateCopied(Button btn)
        {
            var old = btn.Tag as Timer;
            if (old != null) { old.Stop(); old.Dispose(); }

            Color from = IconBtnColor;
            int step = 0;
            var timer = new Timer();
            timer.Interval = 15;
            btn.Tag = timer;
            SetIcon(btn, CheckGlyph, "Kopyalandı");
            timer.Tick += delegate
            {
                if (btn.IsDisposed) { timer.Stop(); timer.Dispose(); return; }
                step++;
                if (step <= 10) Colorize(btn, Lerp(from, CopiedGreen, step / 10f));
                else if (step > 70 && step <= 90) Colorize(btn, Lerp(CopiedGreen, from, (step - 70) / 20f));
                if (step == 70) SetIcon(btn, CopyGlyph, "Kopyala");
                if (step >= 90)
                {
                    timer.Stop();
                    timer.Dispose();
                    btn.Tag = null;
                    Colorize(btn, from);
                }
            };
            timer.Start();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
