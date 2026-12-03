using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;

namespace SkillHub.Infrastructure.Logging;

/// <summary>把 Serilog 事件寫到指定的 stderr TextWriter，確保 stdout 只有驗證結果（001 research R11；006 research R19 移到 Infrastructure 供 Cli 與 Web 共用）。</summary>
public sealed class StderrSink(TextWriter stderr) : ILogEventSink
{
    private readonly ITextFormatter _formatter = new MessageTemplateTextFormatter("[{Level:u3}] {Message:lj}{NewLine}{Exception}");
    private readonly object _gate = new();

    public void Emit(LogEvent logEvent)
    {
        lock (_gate)
        {
            _formatter.Format(logEvent, stderr);
            stderr.Flush();
        }
    }
}
