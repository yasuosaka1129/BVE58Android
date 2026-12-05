using System;

namespace BVE.Unity.Import
{
    /// <summary>
    /// Resolved reference to one sound entry from a BVE vehicle sound section.
    /// The vehicle importer populates these values; the audio runtime only
    /// consumes entries that exist and have a resolved file-system path.
    /// </summary>
    [Serializable]
    public sealed class BveVehicleSoundEntry
    {
        public string Section;
        public string Key;
        public string OriginalPath;
        public string ResolvedPath;
        public bool Exists;
        public string Diagnostic;
    }
}
