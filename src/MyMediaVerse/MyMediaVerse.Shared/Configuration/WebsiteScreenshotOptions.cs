namespace MyMediaVerse.Shared.Configuration
{
    /// <summary>
    /// Settings for rendering website screenshots when a page offers no og:image. Bound from
    /// the "WebsiteScreenshots" configuration section; every value has a code default so no
    /// settings file entry is required. Override with environment variables such as
    /// <c>WebsiteScreenshots__Provider=none</c>.
    /// </summary>
    public class WebsiteScreenshotOptions
    {
        public const string SectionName = "WebsiteScreenshots";

        public const string ThumIoProvider = "thumio";
        public const string NoneProvider = "none";

        /// <summary>Which renderer to use: "thumio" (default) or "none" (screenshots disabled).</summary>
        public string Provider { get; set; } = ThumIoProvider;

        /// <summary>Viewport width requested from the renderer, in pixels.</summary>
        public int Width { get; set; } = 1280;

        /// <summary>
        /// Renders allowed per calendar month before the service stops rendering. Sits under
        /// thum.io's free tier so a bulk import cannot exhaust it mid-run.
        /// </summary>
        public int MonthlyCap { get; set; } = 900;

        /// <summary>
        /// thum.io MD5 Signed key ID (the number shown in the admin panel). Requests are signed
        /// only when both this and <see cref="ThumIoSecretKey"/> are set; otherwise they go out
        /// unauthenticated on the free tier.
        /// </summary>
        public string? ThumIoKeyId { get; set; }

        /// <summary>
        /// thum.io MD5 Signed secret. Never placed in a request URL; it only feeds the per-request
        /// hash. Supply it through the environment, not a settings file.
        /// </summary>
        public string? ThumIoSecretKey { get; set; }

        /// <summary>How long a signed request URL stays valid, counted from when it is built.</summary>
        public int SignatureLifetimeSeconds { get; set; } = 300;

        /// <summary>
        /// Smallest body accepted as a real screenshot. Placeholder images and error pages come
        /// back far below this.
        /// </summary>
        public int MinBytes { get; set; } = 4096;
    }
}
