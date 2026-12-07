using AwesomeAssertions;
using SharpDbg.Cli.Tests.Helpers;
using SharpDbg.DapProtocol;
using SharpDbg.Infrastructure.Debugger;

namespace SharpDbg.Cli.Tests;

// 'var matches = codes.Where(x => x == code).ToList();': the line holds the statement and the lambda's body, in two methods
public class LambdaBreakpointTests(ITestOutputHelper testOutputHelper)
{
	private static readonly string LambdaFile = Path.JoinFromGitRoot("tests", "DebuggableConsoleApp", "Lambdas", "MyLambdaClass.cs");

	// As in Visual Studio and Rider, a breakpoint on the line binds to the statement, and stops once per call, not once per item
	[Fact]
	public async Task SetBreakpoint_WithoutColumnOnLineWithLambda_StopsAtStatement()
	{
		var startSuspended = true;
		var (debugProtocolHost, adapter, p2) = TestHelper.GetRunningDebugProtocolHost(testOutputHelper, startSuspended);
		using var _ = adapter;
		using var __ = new ProcessKiller(p2);
		using var ___ = debugProtocolHost;

		await debugProtocolHost
			.WithInitializeRequest()
			.WithAttachRequest(p2.Id)
			.WaitForInitializedEvent();

		var line = GetLineNumber("same-line-lambda");
		var statementColumn = GetColumnNumber(line, "var matches");
		debugProtocolHost
			.WithBreakpointsRequest(LambdaFile, [new SharpDbgBreakpointRequest(line)])
			.WithConfigurationDoneRequest()
			.WithOptionalResumeRuntime(p2.Id, startSuspended);

		var breakpointEvent = await debugProtocolHost.WaitForEvent<BreakpointEvent>(s => s.Breakpoint.Verified);
		breakpointEvent.Breakpoint.Line.Should().Be(line);
		breakpointEvent.Breakpoint.Column.Should().Be(statementColumn);

		// The second stop is the next pass of the debuggee's loop, not the lambda's next item
		for (var pass = 0; pass < 2; pass++)
		{
			if (pass > 0) debugProtocolHost.WithContinueRequest();
			var stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
			var topFrame = debugProtocolHost.GetTopStackFrame(stoppedEvent.ThreadId!.Value);
			topFrame.Name.Should().EndWith("MyLambdaClass.SameLineLambdaMethod()");
			topFrame.Line.Should().Be(line);
			topFrame.Column.Should().Be(statementColumn);
		}
	}

	// A column inside the lambda binds to the lambda's body, which stops for each item
	[Fact]
	public async Task SetBreakpoint_WithColumnInsideLambda_StopsInLambdaForEachItem()
	{
		var startSuspended = true;
		var (debugProtocolHost, adapter, p2) = TestHelper.GetRunningDebugProtocolHost(testOutputHelper, startSuspended);
		using var _ = adapter;
		using var __ = new ProcessKiller(p2);
		using var ___ = debugProtocolHost;

		await debugProtocolHost
			.WithInitializeRequest()
			.WithAttachRequest(p2.Id)
			.WaitForInitializedEvent();

		var line = GetLineNumber("same-line-lambda");
		var lambdaColumn = GetColumnNumber(line, "x == code");
		debugProtocolHost
			.WithBreakpointsRequest(LambdaFile, [new SharpDbgBreakpointRequest(line, Column: lambdaColumn)])
			.WithConfigurationDoneRequest()
			.WithOptionalResumeRuntime(p2.Id, startSuspended);

		var breakpointEvent = await debugProtocolHost.WaitForEvent<BreakpointEvent>(s => s.Breakpoint.Verified);
		breakpointEvent.Breakpoint.Line.Should().Be(line);
		breakpointEvent.Breakpoint.Column.Should().Be(lambdaColumn);

		for (var item = 0; item < 3; item++)
		{
			if (item > 0) debugProtocolHost.WithContinueRequest();
			var stoppedEvent = await debugProtocolHost.WaitForStoppedEvent();
			var topFrame = debugProtocolHost.GetTopStackFrame(stoppedEvent.ThreadId!.Value);
			topFrame.Name.Should().Contain("<SameLineLambdaMethod>");
			topFrame.Line.Should().Be(line);
			topFrame.Column.Should().Be(lambdaColumn);
		}
	}

	private static int GetLineNumber(string marker) =>
		File.ReadLines(LambdaFile).Index().Single(item => item.Item.Contains(marker)).Index + 1;

	private static int GetColumnNumber(int line, string marker) =>
		File.ReadLines(LambdaFile).ElementAt(line - 1).IndexOf(marker, StringComparison.Ordinal) + 1;
}
