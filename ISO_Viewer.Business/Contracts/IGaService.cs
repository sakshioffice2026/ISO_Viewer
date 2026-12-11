using ISO_Viewer.Business.GA;

namespace ISO_Viewer.Business.Contracts
{
    public interface IGaService
    {
        /// <summary>Folder of the last generation run (null before the first run).</summary>
        string? OutputDirectory { get; }

        /// <summary>Snapshot of state, progress, log, stats and written file names.</summary>
        GaStatus GetStatus();

        /// <summary>SVG preview for PLAN, FRONT or SIDE (null when not available).</summary>
        string? GetPreview(string view);

        /// <summary>Starts loading an FBX file in a background task.</summary>
        (bool Ok, string Error) StartLoad(string fbxPath);

        /// <summary>
        /// Starts GA generation for the loaded model in a background task.
        /// cutElevationsM are manual level cuts in metres (may be empty).
        /// </summary>
        (bool Ok, string Error) StartGenerate(IReadOnlyList<double> cutElevationsM, string outputDirectory);
    }
}