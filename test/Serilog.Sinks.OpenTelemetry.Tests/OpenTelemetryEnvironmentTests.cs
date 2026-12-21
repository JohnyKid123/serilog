using Serilog.Sinks.OpenTelemetry.Configuration;
using Xunit;

namespace Serilog.Sinks.OpenTelemetry.Tests;

public class OpenTelemetryEnvironmentTests
{
    [Fact]
    public void ConfigureFillsOptionsWithEnvironmentVariableValues()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string endpoint = "http://localhost";
        const OtlpProtocol protocol = OtlpProtocol.Grpc;
        const string headers = "header1=1,header2=2";
        const string resourceAttributes = "name1=1,name2=2";
        const string serviceName = "my-service";

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(endpoint, options.Endpoint);
        Assert.Equal(protocol, options.Protocol);
        Assert.Collection(options.Headers,
            e => Assert.Equal(("header1", "1"), (e.Key, e.Value)),
            e => Assert.Equal(("header2", "2"), (e.Key, e.Value)));
        Assert.Collection(options.ResourceAttributes,
            e => Assert.Equal(("name1", "1"), (e.Key, e.Value)),
            e => Assert.Equal(("name2", "2"), (e.Key, e.Value)),
            e => Assert.Equal(("service.name", serviceName), (e.Key, e.Value)));
        return;

        string? GetEnvVar(string name) => name switch
        {
            "OTEL_EXPORTER_OTLP_ENDPOINT" => endpoint,
            "OTEL_EXPORTER_OTLP_HEADERS" => headers,
            "OTEL_RESOURCE_ATTRIBUTES" => resourceAttributes,
            "OTEL_EXPORTER_OTLP_PROTOCOL" => "grpc",
            "OTEL_SERVICE_NAME" => serviceName,
            _ => null
        };
    }

    [Fact]
    public void ExplicitServiceNameOverridesResourceAttribute()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        var resourceAttributes = "service.name=other-service";
        var serviceName = "my-service";

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Collection(options.ResourceAttributes,
            e => Assert.Equal(("service.name", serviceName), (e.Key, e.Value)));
        return;

        string? GetEnvVar(string name) => name switch
        {
            "OTEL_RESOURCE_ATTRIBUTES" => resourceAttributes,
            "OTEL_SERVICE_NAME" => serviceName,
            _ => null
        };
    }

    [Fact]
    public void ConfigureAppendPathToEndpointIfProtocolIsHttpProtobufAndEndpointDoesntEndsWithProperValue()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string endpoint = "http://localhost";
        const OtlpProtocol protocol = OtlpProtocol.HttpProtobuf;

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(endpoint, options.Endpoint);
        Assert.Equal(protocol, options.Protocol);
        return;

        string? GetEnvVar(string name)
             => name switch
             {
                 "OTEL_EXPORTER_OTLP_ENDPOINT" => endpoint,
                 "OTEL_EXPORTER_OTLP_PROTOCOL" => "http/protobuf",
                 _ => null
             };
    }

    [Fact]
    public void ConfigureThrowsIfHeaderEnvIsInvalidFormat()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string headers = "header1";

        var exception = Assert.Throws<ArgumentException>(() => OpenTelemetryEnvironment.Configure(options, GetEnvVar));

        Assert.StartsWith("Invalid item format `header1` in OTEL_EXPORTER_OTLP_HEADERS environment variable.", exception.Message);

        string? GetEnvVar(string name)
             => name switch
             {
                 "OTEL_EXPORTER_OTLP_HEADERS" => headers,
                 _ => null
             };
    }

    [Fact]
    public void ConfigureThrowsIfResourceAttributesEnvIsInvalidFormat()
    {
        BatchedOpenTelemetrySinkOptions options = new();
        const string resourceAttributes = "resource1";

        var exception = Assert.Throws<ArgumentException>(() => OpenTelemetryEnvironment.Configure(options, GetEnvVar));

        Assert.StartsWith("Invalid item format `resource1` in OTEL_RESOURCE_ATTRIBUTES environment variable.", exception.Message);

        string? GetEnvVar(string name)
             => name switch
             {
                 "OTEL_RESOURCE_ATTRIBUTES" => resourceAttributes,
                 _ => null
             };
    }

    [Fact]
    public void GzipCompressionIgnoredWhenProtocolIsGrpc()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Protocol = OtlpProtocol.Grpc
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.None, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "gzip",
                _ => null
            };
    }

    [Fact]
    public void GzipCompressionApplieddWhenProtocolIsHttpProtobuf()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Protocol = OtlpProtocol.HttpProtobuf
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.GZip, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "gzip",
                _ => null
            };
    }

    [Fact]
    public void GzipCompressionAppliedWhenProtocolVariableIsHttpProtobuf()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Protocol = OtlpProtocol.Grpc
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.GZip, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_PROTOCOL" => "http/protobuf",
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "gzip",
                _ => null
            };
    }

    [Fact]
    public void UnrecognizedCompressionSetsOptionToNone()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Compression = OtlpCompression.GZip
        };

        OpenTelemetryEnvironment.Configure(options, GetEnvVar);

        Assert.Equal(OtlpCompression.None, options.Compression);
        return;

        string? GetEnvVar(string name)
            => name switch
            {
                "OTEL_EXPORTER_OTLP_COMPRESSION" => "tardis",
                _ => null
            };
    }

    [Fact]
    public void UnconfiguredCompressionLeavesExistingValueUnchanged()
    {
        BatchedOpenTelemetrySinkOptions options = new()
        {
            Compression = OtlpCompression.GZip
        };

        OpenTelemetryEnvironment.Configure(options, _ => null);

        Assert.Equal(OtlpCompression.GZip, options.Compression);
    }

    [Fact]
    public void LogsEndpointTakesPrecedenceOverGenericEndpoint()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://localhost:5341/ingest/otlp/v1/logs")));

        Assert.Equal("http://collector:4318", options.Endpoint);
        Assert.Equal("http://localhost:5341/ingest/otlp/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://collector:4318/v1/traces", options.TracesEndpoint);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveTracesProtocol);
    }

    [Fact]
    public void TracesEndpointTakesPrecedenceOverGenericEndpoint()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "http://traces:4318/custom")));

        Assert.Equal("http://collector:4318/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://traces:4318/custom", options.TracesEndpoint);
    }

    [Fact]
    public void BothSignalEndpointsReplaceTheGenericEndpoint()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://logs:4318/v1/logs"),
            ("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "http://traces:4318/v1/traces")));

        Assert.Equal("http://logs:4318/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://traces:4318/v1/traces", options.TracesEndpoint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("x")]
    public void AbsentLogsEndpointFallsBackToTheGenericEndpoint(string? logsEndpoint)
    {
        var options = Configure(name => name switch
        {
            "OTEL_EXPORTER_OTLP_ENDPOINT" => "http://collector:4318",
            "OTEL_EXPORTER_OTLP_PROTOCOL" => "http/protobuf",
            "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT" => logsEndpoint,
            _ => null
        });

        Assert.Equal("http://collector:4318/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://collector:4318/v1/traces", options.TracesEndpoint);
    }

    [Fact]
    public void SignalEndpointIsUsedAsGivenWithoutAppendingTheSignalPath()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "  http://collector:4318  "),
            ("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT", "http://collector:4318/v1/traces/")));

        Assert.Equal("http://collector:4318", options.LogsEndpoint);
        Assert.Equal("http://collector:4318/v1/traces/", options.TracesEndpoint);
    }

    [Fact]
    public void GenericHttpEndpointStillGainsTheSignalPaths()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318/mycollector/"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")));

        Assert.Equal("http://collector:4318/mycollector", options.Endpoint);
        Assert.Equal("http://collector:4318/mycollector/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://collector:4318/mycollector/v1/traces", options.TracesEndpoint);
        Assert.Null(options.LogsSignalSettings);
        Assert.Null(options.TracesSignalSettings);
    }

    [Fact]
    public void LogsProtocolTakesPrecedenceAndTracesKeepTheGenericProtocol()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc"),
            ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf")));

        Assert.Equal(OtlpProtocol.Grpc, options.Protocol);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveTracesProtocol);
        Assert.Equal("http://collector:4318/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://collector:4318", options.TracesEndpoint);
    }

    [Fact]
    public void TracesProtocolTakesPrecedenceAndLogsKeepTheGenericProtocol()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4317"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc"),
            ("OTEL_EXPORTER_OTLP_TRACES_PROTOCOL", "http/protobuf")));

        Assert.Equal(OtlpProtocol.Grpc, options.Protocol);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveTracesProtocol);
        Assert.Equal("http://collector:4317", options.LogsEndpoint);
        Assert.Equal("http://collector:4317/v1/traces", options.TracesEndpoint);
    }

    [Fact]
    public void DistinctSignalProtocolsAreBothHonored()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318"),
            ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_TRACES_PROTOCOL", "grpc")));

        Assert.Equal(OtlpProtocol.Grpc, options.Protocol);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveTracesProtocol);
        Assert.Equal("http://collector:4318/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://collector:4318", options.TracesEndpoint);
    }

    [Fact]
    public void MatchingSignalProtocolsApplyWhenTheGenericProtocolIsUnset()
    {
        var options = Configure(
            Env(("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf"),
                ("OTEL_EXPORTER_OTLP_TRACES_PROTOCOL", "http/protobuf")),
            seed: options => options.Protocol = OtlpProtocol.Grpc);

        Assert.Equal(OtlpProtocol.HttpProtobuf, options.Protocol);
        Assert.Null(options.LogsSignalSettings);
        Assert.Null(options.TracesSignalSettings);
        Assert.Equal("http://localhost:4317/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://localhost:4317/v1/traces", options.TracesEndpoint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http/json")]
    [InlineData("HTTP/PROTOBUF")]
    public void UnrecognizedLogsProtocolFallsBackToTheGenericProtocol(string? logsProtocol)
    {
        var options = Configure(name => name switch
        {
            "OTEL_EXPORTER_OTLP_PROTOCOL" => "grpc",
            "OTEL_EXPORTER_OTLP_LOGS_PROTOCOL" => logsProtocol,
            _ => null
        });

        Assert.Equal(OtlpProtocol.Grpc, options.Protocol);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveTracesProtocol);
        Assert.Null(options.LogsSignalSettings);
    }

    [Fact]
    public void UnrecognizedSignalAndGenericProtocolsLeaveTheProgrammaticProtocol()
    {
        var options = Configure(
            Env(("OTEL_EXPORTER_OTLP_PROTOCOL", "http/json"),
                ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "nope")),
            seed: options => options.Protocol = OtlpProtocol.HttpProtobuf);

        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveTracesProtocol);
    }

    [Fact]
    public void LogsHeadersReplaceGenericHeadersForLogsOnly()
    {
        var options = Configure(
            Env(("OTEL_EXPORTER_OTLP_HEADERS", "Authorization=Bearer generic,Tenant=a"),
                ("OTEL_EXPORTER_OTLP_LOGS_HEADERS", "X-Seq-ApiKey=xxxxxx")),
            seed: options => options.Headers["Authorization"] = "Bearer programmatic");

        AssertHeaders(options.Headers, ("Authorization", "Bearer generic"), ("Tenant", "a"));
        Assert.Same(options.Headers, options.EffectiveTracesHeaders);
        AssertHeaders(options.EffectiveLogsHeaders, ("Authorization", "Bearer programmatic"), ("X-Seq-ApiKey", "xxxxxx"));
    }

    [Fact]
    public void TracesHeadersReplaceGenericHeadersForTracesOnly()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_HEADERS", "Authorization=Bearer generic"),
            ("OTEL_EXPORTER_OTLP_TRACES_HEADERS", "X-Trace=1")));

        Assert.Equal("Bearer generic", options.EffectiveLogsHeaders["Authorization"]);
        Assert.False(options.EffectiveLogsHeaders.ContainsKey("X-Trace"));
        AssertHeaders(options.EffectiveTracesHeaders, ("X-Trace", "1"));
    }

    [Fact]
    public void LogsHeadersFallBackToGenericHeadersWhenUnset()
    {
        var options = Configure(Env(("OTEL_EXPORTER_OTLP_HEADERS", "Authorization=Bearer generic")));

        Assert.Same(options.Headers, options.EffectiveLogsHeaders);
        Assert.Same(options.Headers, options.EffectiveTracesHeaders);
        Assert.Equal("Bearer generic", options.EffectiveLogsHeaders["Authorization"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyLogsHeadersDoNotInheritGenericHeaders(string logsHeaders)
    {
        var options = Configure(
            name => name switch
            {
                "OTEL_EXPORTER_OTLP_HEADERS" => "Authorization=Bearer generic",
                "OTEL_EXPORTER_OTLP_LOGS_HEADERS" => logsHeaders,
                _ => null
            },
            seed: options => options.Headers["Tenant"] = "kept");

        AssertHeaders(options.EffectiveLogsHeaders, ("Tenant", "kept"));
        Assert.Equal("Bearer generic", options.EffectiveTracesHeaders["Authorization"]);
        Assert.Equal("kept", options.EffectiveTracesHeaders["Tenant"]);
    }

    [Fact]
    public void SignalHeadersDecodeBaggageEscapesAndLastKeyWins()
    {
        var options = Configure(Env(("OTEL_EXPORTER_OTLP_LOGS_HEADERS", "X-Seq-ApiKey=a%20b,X-Seq-ApiKey=final")));

        Assert.Equal("final", options.EffectiveLogsHeaders["X-Seq-ApiKey"]);
        Assert.Empty(options.EffectiveTracesHeaders);
    }

    [Fact]
    public void InvalidLogsHeadersNameTheLogsVariable()
    {
        var exception = Assert.Throws<ArgumentException>(() => Configure(Env(("OTEL_EXPORTER_OTLP_LOGS_HEADERS", "header1"))));

        Assert.StartsWith("Invalid item format `header1` in OTEL_EXPORTER_OTLP_LOGS_HEADERS environment variable.", exception.Message);
    }

    [Fact]
    public void InvalidTracesHeadersNameTheTracesVariable()
    {
        var exception = Assert.Throws<ArgumentException>(() => Configure(Env(("OTEL_EXPORTER_OTLP_TRACES_HEADERS", "header1"))));

        Assert.StartsWith("Invalid item format `header1` in OTEL_EXPORTER_OTLP_TRACES_HEADERS environment variable.", exception.Message);
    }

    [Fact]
    public void LogsCompressionFollowsTheLogsProtocolAndDoesNotLeakToTraces()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc"),
            ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_COMPRESSION", "gzip")));

        Assert.Equal(OtlpCompression.None, options.Compression);
        Assert.Equal(OtlpCompression.GZip, options.EffectiveLogsCompression);
        Assert.Equal(OtlpCompression.None, options.EffectiveTracesCompression);
    }

    [Fact]
    public void SignalCompressionFallsBackToTheGenericValue()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_COMPRESSION", "gzip")));

        Assert.Equal(OtlpCompression.GZip, options.Compression);
        Assert.Equal(OtlpCompression.GZip, options.EffectiveLogsCompression);
        Assert.Equal(OtlpCompression.GZip, options.EffectiveTracesCompression);
        Assert.Null(options.LogsSignalSettings);
        Assert.Null(options.TracesSignalSettings);
    }

    [Fact]
    public void UnrecognizedLogsCompressionOverridesGenericGzipForLogsOnly()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_COMPRESSION", "gzip"),
            ("OTEL_EXPORTER_OTLP_LOGS_COMPRESSION", "tardis")));

        Assert.Equal(OtlpCompression.GZip, options.Compression);
        Assert.Equal(OtlpCompression.None, options.EffectiveLogsCompression);
        Assert.Equal(OtlpCompression.GZip, options.EffectiveTracesCompression);
    }

    [Fact]
    public void EmptyLogsCompressionDoesNotFallBackToGenericGzip()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_COMPRESSION", "gzip"),
            ("OTEL_EXPORTER_OTLP_LOGS_COMPRESSION", "")));

        Assert.Equal(OtlpCompression.None, options.EffectiveLogsCompression);
        Assert.Equal(OtlpCompression.GZip, options.EffectiveTracesCompression);
    }

    [Fact]
    public void GenericGzipAppliesOnlyToTheSignalWhoseProtocolIsHttp()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc"),
            ("OTEL_EXPORTER_OTLP_COMPRESSION", "gzip"),
            ("OTEL_EXPORTER_OTLP_TRACES_PROTOCOL", "http/protobuf")));

        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveLogsProtocol);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveTracesProtocol);
        Assert.Equal(OtlpCompression.None, options.EffectiveLogsCompression);
        Assert.Equal(OtlpCompression.GZip, options.EffectiveTracesCompression);
    }

    [Fact]
    public void ProgrammaticLogsEndpointSurvivesAGenericEndpointVariable()
    {
        var options = Configure(
            Env(("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4318"),
                ("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")),
            seed: options => options.LogsEndpoint = "http://seq:5341/ingest/otlp/v1/logs");

        Assert.Equal("http://seq:5341/ingest/otlp/v1/logs", options.LogsEndpoint);
        Assert.Equal("http://collector:4318/v1/traces", options.TracesEndpoint);
    }

    [Fact]
    public void LogsEndpointVariableReplacesAProgrammaticLogsEndpoint()
    {
        var options = Configure(
            Env(("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://seq:5341/ingest/otlp/v1/logs")),
            seed: options => options.LogsEndpoint = "http://old:4318/v1/logs");

        Assert.Equal("http://seq:5341/ingest/otlp/v1/logs", options.LogsEndpoint);
    }

    [Fact]
    public void ResourceAttributesAndServiceNameStillApplyAlongsideSignalVariables()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://seq:5341/ingest/otlp/v1/logs"),
            ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_LOGS_HEADERS", "X-Seq-ApiKey=xxxxxx"),
            ("OTEL_RESOURCE_ATTRIBUTES", "name1=1,service.name=other"),
            ("OTEL_SERVICE_NAME", "my-service")));

        Assert.Equal("http://seq:5341/ingest/otlp/v1/logs", options.LogsEndpoint);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveLogsProtocol);
        Assert.Equal("xxxxxx", options.EffectiveLogsHeaders["X-Seq-ApiKey"]);
        Assert.Equal("1", options.ResourceAttributes["name1"]);
        Assert.Equal("my-service", options.ResourceAttributes["service.name"]);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveTracesProtocol);
        Assert.Empty(options.EffectiveTracesHeaders);
    }

    [Fact]
    public void SeqStyleLogsVariablesLeaveTracesOnTheSharedDefaults()
    {
        var options = Configure(Env(
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4317"),
            ("OTEL_EXPORTER_OTLP_PROTOCOL", "grpc"),
            ("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT", "http://localhost:5341/ingest/otlp/v1/logs"),
            ("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL", "http/protobuf"),
            ("OTEL_EXPORTER_OTLP_LOGS_HEADERS", "X-Seq-ApiKey=xxxxxx")));

        Assert.Equal("http://localhost:5341/ingest/otlp/v1/logs", options.LogsEndpoint);
        Assert.Equal(OtlpProtocol.HttpProtobuf, options.EffectiveLogsProtocol);
        Assert.Equal("xxxxxx", options.EffectiveLogsHeaders["X-Seq-ApiKey"]);
        Assert.Equal("http://collector:4317", options.TracesEndpoint);
        Assert.Equal(OtlpProtocol.Grpc, options.EffectiveTracesProtocol);
        Assert.Empty(options.EffectiveTracesHeaders);
        Assert.Equal(OtlpCompression.None, options.EffectiveLogsCompression);
        Assert.Equal(OtlpCompression.None, options.EffectiveTracesCompression);
    }

    static void AssertHeaders(IEnumerable<KeyValuePair<string, string>> actual, params (string Key, string Value)[] expected)
    {
        var map = actual.ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Equal(expected.Length, map.Count);
        foreach (var (key, value) in expected)
            Assert.Equal(value, map[key]);
    }

    static BatchedOpenTelemetrySinkOptions Configure(Func<string, string?> getConfigurationVariable, Action<BatchedOpenTelemetrySinkOptions>? seed = null)
    {
        var options = new BatchedOpenTelemetrySinkOptions();
        seed?.Invoke(options);
        OpenTelemetryEnvironment.Configure(options, getConfigurationVariable);
        return options;
    }

    static Func<string, string?> Env(params (string Name, string? Value)[] pairs)
    {
        var map = new Dictionary<string, string?>(pairs.Length);
        foreach (var (name, value) in pairs)
            map[name] = value;
        return name => map.TryGetValue(name, out var value) ? value : null;
    }
}
