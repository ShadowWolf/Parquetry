using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Parquetry.Interop.Tests.Readers;
using Xunit;

// Makes xUnit create one ReaderContainers for the test run and pass it to
// each test class that takes it in its constructor.
[assembly: AssemblyFixture(typeof(ReaderContainers))]

namespace Parquetry.Interop.Tests.Readers;

/// <summary>
/// Starts the reader containers once for the whole test run and sends files
/// to them.
/// </summary>
public sealed class ReaderContainers : IAsyncLifetime
{
    private const int ContainerPort = 8080;

    /// <summary>
    /// How long a container may take to answer its health check before the
    /// start fails.
    /// </summary>
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long a container may take to answer each request before
    /// reporting failure.
    /// </summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long to wait before sending a request a second time.
    /// </summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How many characters from the end of each of a container's output
    /// streams go into an error message.
    /// </summary>
    private const int MaxOutputLength = 2000;

    private static readonly string ContainersDirectory = Path.Combine(AppContext.BaseDirectory, "Containers");

    // SendAsync applies the time limit.
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly List<IContainer> _containers = [];
    private readonly Dictionary<string, (IContainer Container, Uri Url)> _readers = [];

    // Containers that did not answer a request in time. No more requests are
    // sent to them.
    private readonly ConcurrentDictionary<IContainer, bool> _unresponsive = new();
    private IContainer? _pythonContainer;
    private Uri? _pythonBaseUrl;

    /// <summary>
    /// Builds the images and starts the containers.
    /// </summary>
    public async ValueTask InitializeAsync()
    {
        var tag = HashOfContainerFiles();
        var python = StartAsync("python/Dockerfile", $"parquetry-reader-python:{tag}");
        var spark35 = StartAsync("spark-3.5/Dockerfile", $"parquetry-reader-spark-3.5:{tag}");
        var spark4 = StartAsync("spark-4/Dockerfile", $"parquetry-reader-spark-4:{tag}");

        // Records every container that started, even if another failed, so
        // that DisposeAsync stops it.
        try
        {
            await Task.WhenAll(python, spark35, spark4);
        }
        finally
        {
            foreach (var start in new[] { python, spark35, spark4 })
            {
                if (start.IsCompletedSuccessfully)
                {
                    _containers.Add(start.Result);
                }
            }
        }

        _pythonContainer = python.Result;
        _pythonBaseUrl = BaseUrl(python.Result);
        foreach (var name in new[] { ReaderNames.PyArrow, ReaderNames.Polars, ReaderNames.DuckDb, ReaderNames.SetupFault })
        {
            _readers[name] = (python.Result, new Uri(_pythonBaseUrl, "read/" + name));
        }

        _readers[ReaderNames.Spark35] = (spark35.Result, new Uri(BaseUrl(spark35.Result), "read/spark"));
        _readers[ReaderNames.Spark4] = (spark4.Result, new Uri(BaseUrl(spark4.Result), "read/spark"));
    }

    /// <summary>
    /// Stops and removes the containers.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var container in _containers)
        {
            await container.DisposeAsync();
        }

        _http.Dispose();
    }

    /// <summary>
    /// Gets a file that pyarrow writes in the Python container, by name.
    /// </summary>
    public async Task<byte[]> GetFileAsync(string name, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            "the Python container",
            _pythonContainer!,
            token => _http.GetAsync(new Uri(_pythonBaseUrl!, "files/" + name), token),
            cancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"The Python container answered {(int)response.StatusCode} for the file '{name}': {System.Text.Encoding.UTF8.GetString(body)}");
        }

        return body;
    }

    /// <summary>
    /// Sends a file to a reader and returns what the reader saw, or the
    /// reader's error if it could not read the file.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The reader container failed, did not answer, or did not answer in
    /// time.
    /// </exception>
    public async Task<ReadResult> ReadAsync(string reader, ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
    {
        var (container, url) = _readers[reader];
        using var content = new ReadOnlyMemoryContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using var response = await SendAsync(
            $"the container for the reader '{reader}'",
            container,
            token => _http.PostAsync(url, content, token),
            cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        switch ((int)response.StatusCode)
        {
            case 200:
                using (var document = JsonDocument.Parse(body))
                {
                    return new ReadResult(ParseTable(document.RootElement), null);
                }

            case 422:
                using (var document = JsonDocument.Parse(body))
                {
                    return new ReadResult(null, document.RootElement.GetProperty("error").GetString());
                }

            default:
                throw new InvalidOperationException(
                    $"The container for the reader '{reader}' answered {(int)response.StatusCode}: {body}");
        }
    }

    /// <summary>
    /// Sends one request and returns the response. A request whose
    /// connection ends without a response is sent a second time.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The container did not answer, or did not answer in time.
    /// </exception>
    private async Task<HttpResponseMessage> SendAsync(
        string description,
        IContainer container,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
    {
        if (_unresponsive.ContainsKey(container))
        {
            throw new InvalidOperationException(
                $"No request was sent to {description}, because it did not answer an earlier request within " +
                $"{RequestTimeout.TotalSeconds} seconds. The test that made that request has the details.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            try
            {
                return await send(timeout.Token);
            }
            catch (HttpRequestException)
            {
                await Task.Delay(RetryDelay, timeout.Token);
                return await send(timeout.Token);
            }
        }
        catch (HttpRequestException error)
        {
            throw new InvalidOperationException(
                $"No answer from {description}, after two attempts. A reader in it may have crashed, on this request " +
                $"or on an earlier one. The end of the container's output: {await OutputOf(container)}",
                error);
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            _unresponsive[container] = true;
            throw new InvalidOperationException(
                $"No answer from {description} within {RequestTimeout.TotalSeconds} seconds. A reader in it may be " +
                $"hanging, on this request or on an earlier one. The end of the container's output: {await OutputOf(container)}",
                error);
        }
    }

    private static async Task<IContainer> StartAsync(string dockerfile, string imageName)
    {
        var image = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(ContainersDirectory)
            .WithDockerfile(dockerfile)
            .WithName(imageName)
            .WithCleanUp(false)
            .Build();
        await image.CreateAsync();

        var container = new ContainerBuilder(image)
            .WithPortBinding(ContainerPort, assignRandomHostPort: true)
            // Publishes the port only on the loopback address. Docker's
            // default is every network interface.
            .WithCreateParameterModifier(parameters =>
            {
                var bindings = parameters.HostConfig?.PortBindings?.Values.SelectMany(list => list).ToList() ?? [];
                if (bindings.Count == 0)
                {
                    throw new InvalidOperationException("The container has no port binding to restrict to the loopback address.");
                }

                foreach (var binding in bindings)
                {
                    binding.HostIP = "127.0.0.1";
                }
            })
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(
                request => request.ForPort(ContainerPort).ForPath("/health"),
                wait => wait.WithTimeout(StartTimeout)))
            .Build();
        try
        {
            await container.StartAsync();
        }
        catch (Exception error)
        {
            var output = await OutputOf(container);
            await container.DisposeAsync();
            throw new InvalidOperationException(
                $"The reader container built from Containers/{dockerfile} did not start, or did not answer its health check " +
                $"within {StartTimeout.TotalMinutes} minutes. The end of its output: {output}",
                error);
        }

        return container;
    }

    /// <summary>
    /// Returns the end of a container's output for an error message. Does
    /// not throw if the output cannot be read.
    /// </summary>
    private static async Task<string> OutputOf(IContainer container)
    {
        try
        {
            var (stdout, stderr) = await container.GetLogsAsync();
            return $"standard output: {EndOf(stdout)} standard error: {EndOf(stderr)}";
        }
        catch (Exception error)
        {
            return $"(could not be read: {error.Message})";
        }
    }

    private static string EndOf(string output)
    {
        output = output.Trim();
        if (output.Length == 0)
        {
            return "(none)";
        }

        return output.Length > MaxOutputLength ? output[^MaxOutputLength..] : output;
    }

    /// <summary>
    /// A short hash of the name and contents of every file in the Containers
    /// folder, used as the tag of the images built from it.
    /// </summary>
    private static string HashOfContainerFiles()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var path in Directory.EnumerateFiles(ContainersDirectory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var name = Path.GetRelativePath(ContainersDirectory, path).Replace('\\', '/');
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(name + "\n"));
            hash.AppendData(File.ReadAllBytes(path));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..12];
    }

    private static Uri BaseUrl(IContainer container) =>
        new UriBuilder("http", container.Hostname, container.GetMappedPublicPort(ContainerPort)).Uri;

    private static ReaderTable ParseTable(JsonElement root)
    {
        var columns = root.GetProperty("columns").EnumerateArray()
            .Select(column => new ReaderColumn(
                column.GetProperty("name").GetString()!,
                ParseKind(column.GetProperty("kind").GetString()!),
                column.GetProperty("nativeType").GetString()!,
                column.GetProperty("nullable").ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => null,
                }))
            .ToArray();

        var rows = root.GetProperty("rows").EnumerateArray()
            .Select(row => (IReadOnlyList<object?>)row.EnumerateArray()
                .Select((value, index) => ParseValue(value, columns[index].Kind))
                .ToArray())
            .ToArray();

        return new ReaderTable(columns, rows);
    }

    private static ColumnKind ParseKind(string kind) => kind switch
    {
        "bool" => ColumnKind.Bool,
        "int32" => ColumnKind.Int32,
        "int64" => ColumnKind.Int64,
        "float64" => ColumnKind.Float64,
        "float32" => ColumnKind.Float32,
        "string" => ColumnKind.String,
        _ => ColumnKind.Unknown,
    };

    /// <summary>
    /// Turns one value from the container's response into a .NET value.
    /// Containers/reader_server.py lists the forms.
    /// </summary>
    private static object? ParseValue(JsonElement value, ColumnKind kind)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var text = value.GetString()!;
        return kind switch
        {
            ColumnKind.Bool => text switch
            {
                "true" => true,
                "false" => false,
                _ => throw new FormatException($"'{text}' is not a bool value."),
            },
            ColumnKind.Int32 => int.Parse(text, CultureInfo.InvariantCulture),
            ColumnKind.Int64 => long.Parse(text, CultureInfo.InvariantCulture),
            ColumnKind.Float64 => text switch
            {
                "nan" => double.NaN,
                "inf" => double.PositiveInfinity,
                "-inf" => double.NegativeInfinity,
                _ => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture),
            },
            ColumnKind.Float32 => text switch
            {
                "nan" => float.NaN,
                "inf" => float.PositiveInfinity,
                "-inf" => float.NegativeInfinity,
                _ => ParseFloat32(text),
            },
            _ => text,
        };
    }

    /// <summary>
    /// Parses the text of a 64-bit number that must equal a 32-bit one.
    /// </summary>
    private static float ParseFloat32(string text)
    {
        var wide = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        var narrow = (float)wide;
        if (narrow != wide)
        {
            throw new FormatException($"'{text}' is not a 32-bit floating-point value.");
        }

        return narrow;
    }
}
