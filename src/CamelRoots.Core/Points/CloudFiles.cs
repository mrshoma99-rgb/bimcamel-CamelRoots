using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Points
{
    /// <summary>How a linked point cloud is placed.</summary>
    public enum CloudPlacement { OriginToOrigin, SharedCoordinates }

    /// <summary>One picked file and what will happen to it.</summary>
    public sealed class CloudFilePlan
    {
        public CloudFilePlan(string path, string name, string problem) { Path = path; Name = name; Problem = problem; }
        public string Path { get; }
        /// <summary>The file name Revit will show for the cloud type.</summary>
        public string Name { get; }
        /// <summary>Why it will be skipped, empty when it will be linked.</summary>
        public string Problem { get; }
        public bool WillLink => Problem.Length == 0;
    }

    /// <summary>
    /// Checks picked point cloud files before anything is linked: only ReCap project and scan
    /// files (.rcp, .rcs), no file picked twice, and none that the project already links.
    /// </summary>
    public static class CloudFiles
    {
        public static readonly string[] Extensions = { ".rcp", ".rcs" };

        public static List<CloudFilePlan> Plan(IEnumerable<string> picked, IEnumerable<string> alreadyLinked)
        {
            var linked = new HashSet<string>(alreadyLinked.Select(n => FileName(n ?? "")), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var plans = new List<CloudFilePlan>();
            foreach (var raw in picked)
            {
                var path = (raw ?? "").Trim().Trim('"');
                if (path.Length == 0) continue;
                var name = FileName(path);
                int dot = name.LastIndexOf('.');
                var ext = dot < 0 ? "" : name.Substring(dot);
                string problem =
                    !Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase) ? "Not a ReCap file (.rcp or .rcs)" :
                    !seen.Add(path) ? "Picked twice" :
                    linked.Contains(name) ? "Already linked in this project" : "";
                plans.Add(new CloudFilePlan(path, name, problem));
            }
            return plans;
        }

        /// <summary>The file name after the last / or \, whichever system wrote the path.</summary>
        public static string FileName(string path)
        {
            int cut = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
            return cut < 0 ? path : path.Substring(cut + 1);
        }

        /// <summary>The file filter for an open-file dialog.</summary>
        public const string DialogFilter = "ReCap point clouds (*.rcp;*.rcs)|*.rcp;*.rcs";
    }
}
