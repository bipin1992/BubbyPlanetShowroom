namespace BubbyPlanetShowroom
{
    /// <summary>
    /// App-wide testing switch. Any class can read or set <see cref="Enabled"/>.
    /// This is a general testing flag. It is not limited to messages or phone numbers.
    /// </summary>
    public static class Testing
    {
        public static bool Enabled { get; set; } = false;
    }
}
