namespace CS16Importer
{
    /// <summary>
    /// What a map is meant to be played as. Drives which gameplay systems attach to it:
    /// a <see cref="Bhop"/> map is expected to carry start / finish / checkpoint zones and
    /// a run timer, while a <see cref="Normal"/> map is a plain arena with none of that.
    /// </summary>
    public enum BspMapKind
    {
        /// <summary>Timed run map (bhop / surf / kz). Start, finish and checkpoint zones apply.</summary>
        Bhop = 0,

        /// <summary>Ordinary map with no run timing (de_*, cs_*, aim_*, free roam).</summary>
        Normal = 1
    }
}
