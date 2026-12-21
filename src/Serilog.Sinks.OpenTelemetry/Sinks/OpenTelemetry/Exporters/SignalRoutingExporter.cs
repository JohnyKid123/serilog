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

using OpenTelemetry.Proto.Collector.Logs.V1;
using OpenTelemetry.Proto.Collector.Trace.V1;

namespace Serilog.Sinks.OpenTelemetry.Exporters;

/// <summary>
/// Sends logs and traces through separate exporters when their resolved OTLP settings differ.
/// </summary>
sealed class SignalRoutingExporter : IExporter, IDisposable
{
    readonly IExporter _logs;
    readonly IExporter _traces;

    public SignalRoutingExporter(IExporter logs, IExporter traces)
    {
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _traces = traces ?? throw new ArgumentNullException(nameof(traces));
    }

    public void Export(ExportLogsServiceRequest request) => _logs.Export(request);

    public Task ExportAsync(ExportLogsServiceRequest request) => _logs.ExportAsync(request);

    public void Export(ExportTraceServiceRequest request) => _traces.Export(request);

    public Task ExportAsync(ExportTraceServiceRequest request) => _traces.ExportAsync(request);

    public void Dispose()
    {
        try
        {
            (_logs as IDisposable)?.Dispose();
        }
        finally
        {
            (_traces as IDisposable)?.Dispose();
        }
    }
}
