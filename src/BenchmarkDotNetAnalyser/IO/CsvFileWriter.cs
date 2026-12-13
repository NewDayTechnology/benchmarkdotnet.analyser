using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using CsvHelper;

namespace BenchmarkDotNetAnalyser.IO
{
    [ExcludeFromCodeCoverage]
    public class CsvFileWriter : ICsvFileWriter
    {
        private readonly CsvWriterOptions _options;

        public CsvFileWriter()
            : this(CreateCsvOptions())
        {
        }

        public CsvFileWriter(CsvWriterOptions options)
        {
            _options = options.ArgNotNull(nameof(options));
        }

        public void Write<T>(IEnumerable<T> rows, string filePath)
        {
            rows.ArgNotNull(nameof(rows));
            filePath.ArgNotNull(nameof(filePath));

            Path.GetDirectoryName(filePath).GetOrCreateFullPath();

            using var csvWriter = CsvWriter.ToFile(filePath, _options);

            csvWriter.WriteRecords(rows);

            csvWriter.Flush();
        }

        // Matches the CsvHelper 27 defaults this tool previously used for CSV injection sanitisation.
        private static CsvWriterOptions CreateCsvOptions() =>
            CsvWriterOptions.Default with
            {
                Separator = ',',
                HasHeader = true,
                WriteByteOrderMark = false,
                Injection = CsvInjection.Escape,
                InjectionCharacters = "=@+-",
                InjectionEscape = '\t',
            };
    }
}