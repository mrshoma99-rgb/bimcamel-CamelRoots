using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CamelRoots.Core.Points;
using CamelRoots.Host;
using CamelRoots.Model;
using CamelRoots.Tools;
using CamelRoots.UI;

namespace CamelRoots.Commands
{
    /// <summary>
    /// The Cloud Manager dock pane and the runner it uses. The pane is WPF and Revit-free; every model call it
    /// makes goes through <see cref="RevitRunner"/>, which runs it inside an ExternalEvent, where Revit allows it.
    /// </summary>
    internal static class CloudPaneHost
    {
        public static readonly DockablePaneId PaneId = new DockablePaneId(new Guid("6c1f3e0a-5d7b-4b8e-9a51-2f6c8d4e7b31"));
        private static CloudManagerPane? _pane;
        private static RevitRunner? _runner;
        private static UIApplication? _app;

        /// <summary>Called from OnStartup: the pane must be registered before Revit finishes loading.</summary>
        public static void Register(UIControlledApplication application)
        {
            _runner = new RevitRunner();
            application.RegisterDockablePane(PaneId, "CamelRoots · Point Clouds", new Provider());
            application.ViewActivated += (s, e) => { _app = s as UIApplication; Reload(); };
        }

        public static void Unregister() { }

        private static ICloudModel? Model()
        {
            var uidoc = _app?.ActiveUIDocument;
            if (uidoc == null || uidoc.Document.IsFamilyDocument) return null;
            return new RevitModel(uidoc);
        }

        /// <summary>Read the model again. Runs only where the API is open: an event, a command or the runner.</summary>
        public static void Reload()
        {
            if (_pane == null) return;
            try { _pane.Reload(); } catch (Exception) { /* the pane never breaks Revit */ }
        }

        public static void Toggle(UIApplication app)
        {
            _app = app;
            var pane = app.GetDockablePane(PaneId);
            if (pane.IsShown()) pane.Hide();
            else { pane.Show(); Reload(); }
        }

        public static void Use(UIApplication app) => _app = app;

        private sealed class Provider : IDockablePaneProvider
        {
            public void SetupDockablePane(DockablePaneProviderData data)
            {
                _pane = new CloudManagerPane(Model, _runner!);
                data.FrameworkElement = _pane;
                data.InitialState = new DockablePaneState { DockPosition = DockPosition.Right };
                data.VisibleByDefault = false;
            }
        }

        /// <summary>Queues work for Revit's API thread. Each Raise empties the queue in one ExternalEvent.</summary>
        internal sealed class RevitRunner : IModelRunner, IExternalEventHandler
        {
            private readonly ConcurrentQueue<Action<UIApplication>> _work = new ConcurrentQueue<Action<UIApplication>>();
            private readonly ExternalEvent _event;

            public RevitRunner() { _event = ExternalEvent.Create(this); }

            public void Run(Action work) => Queue(app => work());

            public void PickBox(Action<(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)?> done) =>
                Queue(app =>
                {
                    var uidoc = app.ActiveUIDocument;
                    done(uidoc == null ? null : new RevitModel(uidoc).PickCloudBox());
                });

            private void Queue(Action<UIApplication> work)
            {
                _work.Enqueue(work);
                _event.Raise();
            }

            public void Execute(UIApplication app)
            {
                _app = app;
                while (_work.TryDequeue(out var w))
                {
                    try { w(app); }
                    catch (Exception ex) { TaskDialog.Show("CamelRoots", "Point cloud step failed.\n\n" + ex.Message); }
                }
            }

            public string GetName() => "CamelRoots point clouds";
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class CloudManagerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try { CloudPaneHost.Toggle(commandData.Application); return Result.Succeeded; }
            catch (Exception ex) { TaskDialog.Show("CamelRoots", "The Cloud Manager could not open.\n\n" + ex.Message); return Result.Failed; }
        }
    }

    /// <summary>Drag a rectangle; only the points inside it stay visible.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class CloudBoxCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            var model = new RevitModel(uidoc);
            if (!model.ViewTakesBox())
            {
                TaskDialog.Show("CamelRoots", "Open a plan, section, elevation or orthographic 3D view first.");
                return Result.Cancelled;
            }
            var box = model.PickCloudBox();
            if (box == null) return Result.Cancelled;
            var b = box.Value;
            // A side the view looks along comes back open (±1e9): no plane on that axis.
            double? lo = b.MinZ < -1e8 ? (double?)null : b.MinZ, hi = b.MaxZ > 1e8 ? (double?)null : b.MaxZ;
            var planes = CloudFilter.Box(b.MinX, b.MinY, b.MaxX, b.MaxY, lo, hi);
            var r = model.FilterClouds(planes);
            CloudSession.Push(planes);
            CloudPaneHost.Reload();
            return Report(r);
        }

        internal static Result Report(WriteResult r)
        {
            if (r.Failures.Count > 0) TaskDialog.Show("CamelRoots", string.Join("\n", r.Failures.Take(5)));
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class CloudLevelsCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            var r = Show(uidoc, m => new CloudLevelsWindow(m, owner));
            CloudPaneHost.Reload();
            return r;
        }
    }

    /// <summary>Step back through the filters the ribbon tools set this session.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class CloudUndoCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) =>
            CloudBoxCommand.Report(new RevitModel(uidoc).FilterClouds(CloudSession.History.Undo()));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class CloudRedoCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) =>
            CloudBoxCommand.Report(new RevitModel(uidoc).FilterClouds(CloudSession.History.Redo()));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class CloudResetCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            CloudSession.Push(new List<Plane3>());
            var r = CloudBoxCommand.Report(new RevitModel(uidoc).FilterClouds(new List<Plane3>()));
            CloudPaneHost.Reload();
            return r;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class CloudExportCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new CloudExportWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class DxfFamilyCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new DxfFamilyWindow(m, owner));
    }

    /// <summary>Link a .pts, .xyz, .txt or .csv point file as a Revit point cloud, read by our own engine.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class AsciiCloudCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Link an ASCII point cloud",
                Filter = "Point files (*.pts;*.xyz;*.txt;*.csv)|*.pts;*.xyz;*.txt;*.csv|All files (*.*)|*.*",
            };
            if (dlg.ShowDialog() != true) return Result.Cancelled;
            var r = new RevitModel(uidoc).ImportAsciiCloud(dlg.FileName);
            CloudPaneHost.Reload();
            return CloudBoxCommand.Report(r);
        }
    }
}
