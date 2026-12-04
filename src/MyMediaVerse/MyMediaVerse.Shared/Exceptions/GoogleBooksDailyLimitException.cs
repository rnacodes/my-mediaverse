namespace MyMediaVerse.Shared.Exceptions
{
    /// <summary>
    /// Thrown when Google Books answers that the API key's daily quota is used up. Nothing
    /// succeeds again until the quota resets, so batch jobs stop at the first one instead of
    /// spending the rest of their run on calls that are certain to fail.
    /// </summary>
    public class GoogleBooksDailyLimitException : Exception
    {
        public GoogleBooksDailyLimitException()
            : base("Google Books daily limit reached. Lookups resume when the quota resets.")
        {
        }
    }
}
