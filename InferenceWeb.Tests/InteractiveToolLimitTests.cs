using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using TensorSharp;
using TensorSharp.Cli;
using TensorSharp.Models;
using TensorSharp.Runtime;
using TensorSharp.AgentHost.Skills;

namespace InferenceWeb.Tests;

public sealed class InteractiveToolLimitTests
{
    [Fact]
    public void ToolOnlyFinalRoundReportsThatItWasNotExecuted()
    {
        string path = Path.Combine(Path.GetTempPath(), "ts-tool-limit-" + Guid.NewGuid().ToString("N") + ".gguf");
        BackendFailureWarmupTests.WriteProbeGguf(path);
        try
        {
            using var model = new ToolOnlyModel(path);
            var runner = new FakeRunner();
            var session = new InteractiveSession(model, path, BackendType.Cpu, null,
                new Renderer(), SamplingConfig.Greedy, null, false, 256, NullLogger.Instance,
                skillOptions: new SkillHostOptions { Enabled = false, MaxRounds = 1, MaxRoundsSpecified = true },
                codeRunner: runner) { PrefixCacheEnabled = false };
            using var input = new StringReader("list files\n/exit\n");
            using var output = new StringWriter();
            TextWriter original = Console.Out;
            Console.SetOut(output);
            try { session.RunWithInput(input, allowSteering: false); }
            finally { Console.SetOut(original); }
            Assert.Equal(1, runner.Executions);
            Assert.DoesNotContain("[error]", output.ToString());
            Assert.Contains("did not provide a final answer", output.ToString());
            Assert.Contains("not executed", output.ToString());
            Assert.Contains("Last tool result (not a model answer):", output.ToString());
            Assert.Contains("alpha.md", output.ToString());
            Assert.Contains("[tool] shell", output.ToString());
            Assert.Contains("[tool output]", output.ToString());
            Assert.DoesNotContain("[skill] shell ?", output.ToString());
        }
        finally { File.Delete(path); }
    }

    private sealed class FakeRunner : ICodeRunner
    {
        public int Executions;
        public bool CanRun => true;
        public string UnavailableReason => null;
        public ToolFunction Declare() => new() { Name = "shell", Description = "Run a command." };
        public SkillToolResult Execute(ToolCall call, IReadOnlyList<CodeInputFile> inputFiles = null,
            Action<string> onOutput = null, SessionWorkspace workspace = null,
            IReadOnlyList<string> skillDirectories = null)
        {
            Executions++;
            return new(true, "exit 0\nalpha.md\nbeta.md", null, null);
        }
    }

    private sealed class Renderer : IPromptRenderer
    {
        public string Render(string template, List<ChatMessage> messages, bool addGenerationPrompt = true,
            string architecture = null, List<ToolFunction> tools = null, bool enableThinking = false)
            => "abcdefgh" + string.Join("\n", messages.Select(message => message.Content));
    }

    private sealed class ToolOnlyModel : ModelBase
    {
        private const string Reply = "<tool_call>\n{\"name\":\"shell\",\"arguments\":{\"command\":\"Get-ChildItem\"}}\n</tool_call>";
        private int _next;
        public ToolOnlyModel(string path) : base(path, BackendType.Cpu)
        {
            Config = new ModelConfig { Architecture = "qwen35", VocabSize = 128, NumLayers = 1 };
            Tokenizer = new CharacterTokenizer();
        }
        protected override float[] ForwardCore(int[] tokens)
        {
            if (tokens.Length > 1) _next = 0;
            var logits = new float[128];
            logits[_next < Reply.Length ? Reply[_next++] : 1] = 100;
            return logits;
        }
        protected override void ResetKVCacheCore() => _next = 0;
    }

    private sealed class CharacterTokenizer : ITokenizer
    {
        public string[] Vocab => Enumerable.Range(0, 128).Select(i => ((char)i).ToString()).ToArray();
        public int VocabSize => 128;
        public int BosTokenId => -1;
        public int[] EosTokenIds => new[] { 1 };
        public bool IsEos(int id) => id == 1;
        public int LookupToken(string token) => token.Length == 1 ? token[0] : -1;
        public List<int> Encode(string text, bool addSpecial = true) => text.Select(c => (int)c).ToList();
        public string Decode(List<int> tokens) => new(tokens.Select(id => (char)id).ToArray());
        public void AppendTokenBytes(int token, List<byte> bytes) => bytes.AddRange(Encoding.UTF8.GetBytes(((char)token).ToString()));
    }
}
