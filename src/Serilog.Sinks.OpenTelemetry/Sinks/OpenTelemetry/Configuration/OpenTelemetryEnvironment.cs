// Copyright © Serilog Contributors
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

namespace Serilog.Sinks.OpenTelemetry.Configuration;

static class OpenTelemetryEnvironment
{
    const string ProtocolVarName = "OTEL_EXPORTER_OTLP_PROTOCOL";
    const string LogsProtocolVarName = "OTEL_EXPORTER_OTLP_LOGS_PROTOCOL";
    const string TracesProtocolVarName = "OTEL_EXPORTER_OTLP_TRACES_PROTOCOL";

    const string CompressionVarName = "OTEL_EXPORTER_OTLP_COMPRESSION";
    const string LogsCompressionVarName = "OTEL_EXPORTER_OTLP_LOGS_COMPRESSION";
    const string TracesCompressionVarName = "OTEL_EXPORTER_OTLP_TRACES_COMPRESSION";

    const string EndpointVarName = "OTEL_EXPORTER_OTLP_ENDPOINT";
    const string LogsEndpointVarName = "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT";
    const string TracesEndpointVarName = "OTEL_EXPORTER_OTLP_TRACES_ENDPOINT";

    const string HeaderVarName = "OTEL_EXPORTER_OTLP_HEADERS";
    const string LogsHeaderVarName = "OTEL_EXPORTER_OTLP_LOGS_HEADERS";
    const string TracesHeaderVarName = "OTEL_EXPORTER_OTLP_TRACES_HEADERS";

    const string ResourceAttributesVarName = "OTEL_RESOURCE_ATTRIBUTES";
    const string ServiceNameVarName = "OTEL_SERVICE_NAME";

    const string LogsPath = "v1/logs";
    const string TracesPath = "v1/traces";

    /// <summary>
    /// Applies OTLP exporter environment variables to <paramref name="options"/>.
    /// Signal-specific <c>OTEL_EXPORTER_OTLP_LOGS_*</c> and <c>OTEL_EXPORTER_OTLP_TRACES_*</c>
    /// variables take precedence over the shared <c>OTEL_EXPORTER_OTLP_*</c> variables. A signal
    /// with no specific variable falls back to the shared one, then to the value already on
    /// <paramref name="options"/>. Per-signal endpoint URLs are used as given; the shared endpoint
    /// is a base URL and gains <c>/v1/logs</c> or <c>/v1/traces</c> when the signal's protocol is
    /// <see cref="OtlpProtocol.HttpProtobuf"/>.
    /// </summary>
    public static void Configure(BatchedOpenTelemetrySinkOptions options, Func<string, string?> getConfigurationVariable)
    {
        options.LogsSignalSettings = null;
        options.TracesSignalSettings = null;

        var programmaticProtocol = options.Protocol;
        var programmaticCompression = options.Compression;
        var programmaticHeaders = new Dictionary<string, string>(options.Headers);
        var logsEndpointExplicit = options.HasExplicitLogsEndpoint;
        var tracesEndpointExplicit = options.HasExplicitTracesEndpoint;

        var genericProtocolValue = getConfigurationVariable(ProtocolVarName);
        var logsProtocolValue = getConfigurationVariable(LogsProtocolVarName);
        var tracesProtocolValue = getConfigurationVariable(TracesProtocolVarName);

        var logsProtocol = ResolveProtocol(logsProtocolValue, genericProtocolValue, programmaticProtocol);
        var tracesProtocol = ResolveProtocol(tracesProtocolValue, genericProtocolValue, programmaticProtocol);

        // The shared Protocol property is the value both signals agree on, or the generic/programmatic
        // fallback when they don't. Divergent signals are stored separately below.
        if (TryParseProtocol(genericProtocolValue, out var genericProtocol))
            options.Protocol = genericProtocol;
        else if (logsProtocol == tracesProtocol)
            options.Protocol = logsProtocol;

        var genericCompressionValue = getConfigurationVariable(CompressionVarName);
        var logsCompressionValue = getConfigurationVariable(LogsCompressionVarName);
        var tracesCompressionValue = getConfigurationVariable(TracesCompressionVarName);

        var logsCompression = ResolveCompression(logsCompressionValue, genericCompressionValue, logsProtocol, programmaticCompression);
        var tracesCompression = ResolveCompression(tracesCompressionValue, genericCompressionValue, tracesProtocol, programmaticCompression);

        if (logsCompression == tracesCompression)
            options.Compression = logsCompression;
        else if (genericCompressionValue != null)
            options.Compression = ResolveCompression(signalValue: null, genericCompressionValue, options.Protocol, programmaticCompression);

        var genericHeadersValue = getConfigurationVariable(HeaderVarName);
        var logsHeadersValue = getConfigurationVariable(LogsHeaderVarName);
        var tracesHeadersValue = getConfigurationVariable(TracesHeaderVarName);

        // Generic headers overlay programmatic ones in place, preserving the dictionary the caller holds.
        // A signal-specific header list replaces the generic list for that signal (it does not merge with it);
        // programmatic headers remain the base, matching the OTLP SDK's per-signal options.
        if (genericHeadersValue != null)
            OverlayHeaders(genericHeadersValue, options.Headers, HeaderVarName);

        Dictionary<string, string>? logsHeaders = null;
        if (logsHeadersValue != null)
        {
            logsHeaders = new Dictionary<string, string>(programmaticHeaders);
            OverlayHeaders(logsHeadersValue, logsHeaders, LogsHeaderVarName);
        }

        Dictionary<string, string>? tracesHeaders = null;
        if (tracesHeadersValue != null)
        {
            tracesHeaders = new Dictionary<string, string>(programmaticHeaders);
            OverlayHeaders(tracesHeadersValue, tracesHeaders, TracesHeaderVarName);
        }

        if (getConfigurationVariable(EndpointVarName) is { Length: > 1 } genericEndpoint)
            options.Endpoint = genericEndpoint;

        ApplySignalEndpoint(options, getConfigurationVariable(LogsEndpointVarName), logsEndpointExplicit, logsProtocol, LogsPath, logs: true);
        ApplySignalEndpoint(options, getConfigurationVariable(TracesEndpointVarName), tracesEndpointExplicit, tracesProtocol, TracesPath, logs: false);

        var logsHeaderSet = (IReadOnlyDictionary<string, string>?)logsHeaders ?? (IReadOnlyDictionary<string, string>)options.Headers;
        var tracesHeaderSet = (IReadOnlyDictionary<string, string>?)tracesHeaders ?? (IReadOnlyDictionary<string, string>)options.Headers;

        if (logsProtocol != options.Protocol || logsCompression != options.Compression || !ReferenceEquals(logsHeaderSet, options.Headers))
            options.LogsSignalSettings = new OtlpSignalSettings(logsProtocol, logsCompression, logsHeaderSet);

        if (tracesProtocol != options.Protocol || tracesCompression != options.Compression || !ReferenceEquals(tracesHeaderSet, options.Headers))
            options.TracesSignalSettings = new OtlpSignalSettings(tracesProtocol, tracesCompression, tracesHeaderSet);

        FillHeadersResourceAttributesIfPresent(getConfigurationVariable(ResourceAttributesVarName), options.ResourceAttributes);

        if (getConfigurationVariable(ServiceNameVarName) is { Length: > 1 } serviceName)
            options.ResourceAttributes[SemanticConventions.AttributeServiceName] = serviceName;
    }

    static void ApplySignalEndpoint(
        BatchedOpenTelemetrySinkOptions options,
        string? signalEndpoint,
        bool alreadyExplicit,
        OtlpProtocol signalProtocol,
        string relativePath,
        bool logs)
    {
        if (IsPresent(signalEndpoint))
        {
            Assign(signalEndpoint);
            return;
        }

        // An explicit LogsEndpoint/TracesEndpoint wins over the shared endpoint, including one supplied
        // by OTEL_EXPORTER_OTLP_ENDPOINT. Leave it alone when this signal has no variable of its own.
        if (alreadyExplicit || signalProtocol == options.Protocol)
            return;

        var baseEndpoint = options.Endpoint;
        string? resolved = baseEndpoint == null
            ? null
            : signalProtocol == OtlpProtocol.HttpProtobuf
                ? $"{baseEndpoint}/{relativePath}"
                : baseEndpoint;
        Assign(resolved);
        return;

        void Assign(string? value)
        {
            if (logs)
                options.LogsEndpoint = value;
            else
                options.TracesEndpoint = value;
        }
    }

    static bool IsPresent(string? value) =>
        value != null && value.Trim().Length > 1;

    static OtlpProtocol ResolveProtocol(string? signalValue, string? genericValue, OtlpProtocol fallback)
    {
        if (TryParseProtocol(signalValue, out var signal))
            return signal;
        if (TryParseProtocol(genericValue, out var generic))
            return generic;
        return fallback;
    }

    static bool TryParseProtocol(string? value, out OtlpProtocol protocol)
    {
        switch (value)
        {
            case "http/protobuf":
                protocol = OtlpProtocol.HttpProtobuf;
                return true;
            case "grpc":
                protocol = OtlpProtocol.Grpc;
                return true;
            default:
                protocol = default;
                return false;
        }
    }

    static OtlpCompression ResolveCompression(string? signalValue, string? genericValue, OtlpProtocol protocol, OtlpCompression fallback)
    {
        var chosen = signalValue ?? genericValue;
        if (chosen == null)
            return fallback;

        if (chosen == "gzip" && protocol == OtlpProtocol.HttpProtobuf)
            return OtlpCompression.GZip;

        return OtlpCompression.None;
    }

    static void OverlayHeaders(string config, IDictionary<string, string> headers, string variableName)
    {
        foreach (var (key, value) in BaggageFormat.DecodeBaggageString(config, variableName))
        {
            headers[key] = value;
        }
    }

    static void FillHeadersResourceAttributesIfPresent(string? config, IDictionary<string, object> resourceAttributes)
    {
        if (config == null) return;
        foreach (var (key, value) in BaggageFormat.DecodeBaggageString(config, ResourceAttributesVarName))
        {
            resourceAttributes[key] = value;
        }
    }
}
