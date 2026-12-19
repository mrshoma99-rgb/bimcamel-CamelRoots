using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.Tools;
using CamelRoots.UI;

using Condition = CamelRoots.Core.Filtering.Condition;

namespace CamelRoots.Studio
{
    internal static class Program
    {
        /// <summary>Every screen the Studio can open, by id, in the order a launcher or a shoot lists them.</summary>
        private static readonly (string Id, string Caption, Func<Window> Open)[] Screens =
        {
            ("data-link", "Data Link: model categories", DataLink),
            ("data-link-annotation", "Data Link: annotation categories", DataLinkAnnotation),
            ("data-link-edit", "Data Link: edit in Revit", DataLinkEdit),
            ("data-link-review", "Data Link: review before writing", DataLinkReview),
            ("smart-filter", "Smart Filter", SmartFilter),
            ("renumber", "Renumber", Renumber),
            ("rename", "Rename", Rename),
            ("sheet-maker", "Sheet Maker", SheetMaker),
        };

        [STAThread]
        public static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (args.Length >= 2 && args[0] == "shoot")
            {
                var only = args.Length >= 3 && args[2] != "all" ? new HashSet<string>(args[2].Split(',').Select(s => s.Trim())) : null;
                return Shoot(args[1], only);
            }
            Launcher();
            return 0;
        }

        // ── Sample screens ──

        private static SampleModel NoSelection()
        {
            var m = new SampleModel();
            m.SelectionIds.Clear();
            return m;
        }

        private static DataLinkWindow DataLinkOpen()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.Demo(new[] { "Doors", "Windows" },
                   new[] { "Mark", "Comments", "Type Mark", "Fire Rating", "Width", "Height", "Head Height", "Frame Material", "Workset" },
                   new[] { "Finish", "Cost" });
            return w;
        }

        private static Window DataLink() => DataLinkOpen();

        private static Window DataLinkAnnotation()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.DemoAnnotation(new[] { "Room Tags", "Text Notes" });
            return w;
        }

        private static Window DataLinkEdit()
        {
            var tables = DataLinkOpen().DemoTables();
            return new TableEditor(tables, null!);
        }

        private static Window DataLinkReview()
        {
            var model = NoSelection();
            var tables = DataLinkOpen().DemoTables();
            var edited = tables.Select(t => Edit(t)).ToList();
            var current = edited.Select(model.CurrentFor).ToList();
            var set = TableDiff.Compute(current, edited);
            return ChangeReview.Demo(set, new[] { "Sheet 'Notes' has no Element Id column and was skipped." });
        }

        /// <summary>The kind of edits a user makes in Excel: marks, a type value, a typo, a read-only cell.</summary>
        private static ParamTable Edit(ParamTable t)
        {
            var copy = new ParamTable(t.Name);
            copy.Columns.AddRange(t.Columns);
            int mark = t.IndexOfKey("i:bip:-1001203"), fire = t.IndexOfKey("t:bip:-1001103"), head = t.IndexOfKey("i:bip:-1001125"), work = t.IndexOfKey("i:bip:-1002068");
            long fireType = t.Rows.Count > 0 ? t.Rows[0].TypeId : -1;
            for (int r = 0; r < t.Rows.Count; r++)
            {
                var src = t.Rows[r];
                var values = new string?[t.Columns.Count];
                for (int c = 0; c < values.Length; c++) values[c] = src[c];
                if (mark >= 0 && r < 12) values[mark] = (t.Name == "Doors" ? "D-" : "W-") + (101 + r);
                if (fire >= 0 && src.TypeId == fireType) values[fire] = "FD90";
                if (head >= 0 && r == 5) values[head] = "2l00";
                if (work >= 0 && r == 2) values[work] = "Architecture";
                copy.Rows.Add(new ParamRow(src.ElementId, src.TypeId, values, r + 2));
            }
            return copy;
        }

        private static Window SmartFilter()
        {
            var w = new SmartFilterWindow(NoSelection(), IntPtr.Zero);
            w.Demo(new[] { "Doors" },
                   new[] { new Condition("Fire Rating", Op.BeginsWith, "FD"), new Condition("Frame Material", Op.Equals, "Timber") },
                   matchAll: true, colourBy: "Fire Rating");
            return w;
        }

        private static Window Renumber()
        {
            var s = RenumberState.Current;
            s.Format.Digits = 2;
            s.PerLevel = false;
            var w = new RenumberWindow(new SampleModel(), IntPtr.Zero);
            Set(w, "Prefix", "L1-D");
            return w;
        }

        private static Window Rename()
        {
            var w = new RenameWindow(new SampleModel(), IntPtr.Zero);
            w.DemoTickAll();
            Set(w, "Find", "-");
            Set(w, "Replace", " ");
            Set(w, "Prefix", "BC_");
            return w;
        }

        private static Window SheetMaker()
        {
            var w = new SheetMakerWindow(new SampleModel(), IntPtr.Zero);
            var paste = Find<TextBox>(w, t => t.AcceptsReturn);
            if (paste != null)
                paste.Text = "A-104\tThird Floor Plan\nA-105\tRoof Plan\nA-101\tGround Floor Plan\nA-202\tElevations - Courtyard\nA-302\tSections - Core\nA-401\tStair Details\nA-402\tToilet Details\nA-501\t\nA-602\tWindow Schedule";
            return w;
        }

        // ── Driving controls the way a user would ──

        private static void Set(DependencyObject root, string label, string text)
        {
            var e = Find<FrameworkElement>(root, f => AutomationProperties.GetName(f) == label);
            switch (e)
            {
                case TextBox tb: tb.Text = text; break;
                case ComboBox cb: cb.Text = text; cb.SelectedItem = text; break;
            }
        }

        private static T? Find<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is T t && match(t)) return t;
                var deeper = Find(child, match);
                if (deeper != null) return deeper;
            }
            return null;
        }

        // ── Launcher ──

        private static void Launcher()
        {
            var w = new Window { Title = "CamelRoots Studio", Width = 360, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            Skin.Apply(w);
            w.SetResourceReference(Control.BackgroundProperty, "Bg");
            var stack = new StackPanel { Margin = new Thickness(16) };
            stack.Children.Add(Ui.Text("CamelRoots Studio", 16, "Text", FontWeights.SemiBold));
            stack.Children.Add(Ui.Muted("Every tool window over sample data. Nothing here touches Revit."));
            foreach (var s in Screens)
            {
                var open = s.Open;
                var b = Ui.Button(s.Caption, () => { var t = open(); t.Show(); });
                b.Margin = new Thickness(0, 8, 0, 0);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                stack.Children.Add(b);
            }
            w.Content = stack;
            w.Closed += (s, e) => Application.Current.Shutdown();
            w.Show();
            Application.Current.Run();
        }

        // ── Shoot ──

        private static int Shoot(string dir, HashSet<string>? only)
        {
            Directory.CreateDirectory(dir);
            var log = new List<string>();
            int failed = 0;
            foreach (var s in Screens)
            {
                if (only != null && !only.Contains(s.Id)) continue;
                var sw = Stopwatch.StartNew();
                try
                {
                    var w = s.Open();
                    w.WindowStartupLocation = WindowStartupLocation.Manual;
                    w.Left = 0;
                    w.Top = 0;
                    w.ShowActivated = false;
                    w.Show();
                    for (int i = 0; i < 6; i++) ToolWindow.DoEvents();
                    w.UpdateLayout();
                    ToolWindow.DoEvents();
                    var root = (FrameworkElement)w.Content;
                    var path = Path.Combine(dir, s.Id + ".png");
                    Save(root, path);
                    w.Close();
                    log.Add("ok    " + s.Id + "  " + sw.ElapsedMilliseconds + " ms  " + (int)root.ActualWidth + "x" + (int)root.ActualHeight);
                }
                catch (Exception ex)
                {
                    failed++;
                    log.Add("FAIL  " + s.Id + "  " + ex);
                }
            }
            if (only != null)
                foreach (var id in only.Where(id => Screens.All(s => s.Id != id)))
                {
                    failed++;
                    log.Add("FAIL  " + id + "  no such screen. Known: " + string.Join(", ", Screens.Select(s => s.Id)));
                }
            File.WriteAllLines(Path.Combine(dir, "_log.txt"), log);
            return failed == 0 ? 0 : 1;
        }

        /// <summary>Render at twice the pixel density, so text stays sharp when the image is zoomed.</summary>
        private static void Save(FrameworkElement root, string path)
        {
            const double scale = 2;
            int w = (int)Math.Ceiling(root.ActualWidth * scale), h = (int)Math.Ceiling(root.ActualHeight * scale);
            var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(visual);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(path);
            enc.Save(f);
        }
    }
}
