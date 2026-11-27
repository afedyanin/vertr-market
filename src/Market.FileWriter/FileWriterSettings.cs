namespace Market.FileWriter;

/// <summary>
/// Settings for writing the order book stream to files.
/// </summary>
public class FileWriterSettings
{
    public const string SectionName = nameof(FileWriterSettings);

    /// <summary>
    /// Directory for <c>books_YYYY-MM-DD.bin.gz</c> files. A relative path
    /// is resolved from the application's working directory. In Docker the
    /// host directory is mounted here.
    /// </summary>
    public string OutputDirectory { get; set; } = "books";
}
