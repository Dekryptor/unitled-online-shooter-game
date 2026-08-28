namespace CS16Importer
{
    /// <summary>
    /// What to do when a map's sky cannot be resolved — either worldspawn carries no
    /// <c>skyname</c>, or the <c>gfx/env/&lt;skyname&gt;{ft,bk,lf,rt,up,dn}</c> files are absent.
    /// </summary>
    public enum BspSkyFallback
    {
        /// <summary>Leave the scene skybox unset. Unity then draws its stock procedural sky.</summary>
        None = 0,

        /// <summary>
        /// Build a <c>CS16Importer/GradientSky</c> material tinted from the map's own baked
        /// lighting, so every map gets a sky that belongs to it rather than Unity's default.
        /// </summary>
        Gradient = 1
    }
}
