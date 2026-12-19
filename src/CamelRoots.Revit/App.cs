using Autodesk.Revit.UI;
namespace CamelRoots
{
    public sealed class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application) => Result.Succeeded;
        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
