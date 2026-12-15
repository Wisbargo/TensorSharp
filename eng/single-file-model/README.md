# Single executable with a bundled GGUF (experiment)

This opt-in mode reuses the existing CLI and chat pipeline. Normal builds are
unchanged. Supply a supported, text-capable GGUF below 1.5 GB. The local runnable
build uses Qwen3.5 0.8B Q4_K_M (see the pinned source below). The existing 9B model is too large for this
managed-resource experiment. Tiny models have substantially weaker capabilities.

## Runnable local build

Run `artifacts/single-file-model/publish/TensorSharp.Cli.exe` with no arguments
for interactive chat. The former synthetic executable at
`artifacts/single-file-validation/final/TensorSharp.Cli.exe` was replaced with
the same real-model executable. Other old validation outputs are not deliverables.

Pinned model source: [bartowski/Qwen_Qwen3.5-0.8B-GGUF](https://huggingface.co/bartowski/Qwen_Qwen3.5-0.8B-GGUF/tree/f36b1ea49a332ede8fe5f389bbf5b3575ef71f48),
file `Qwen_Qwen3.5-0.8B-Q4_K_M.gguf` (579,615,840 bytes).
Model SHA256: `fb044e93939a70469c905781334f5de1e6c8b608ced6cbc8c9249bd4127d9526`.
The checkpoint's model card declares Apache-2.0. Preserve required upstream
license/attribution material before redistributing a model-containing EXE.

From the repository root, in PowerShell:

```powershell
dotnet publish .\TensorSharp.Cli\TensorSharp.Cli.csproj -c Release -r win-x64 --self-contained true -p:BundledModelPath="D:\Projects\AI-ML\CSharp\TensorSharp\artifacts\single-file-model\source\Qwen_Qwen3.5-0.8B-Q4_K_M.gguf" -p:TensorSharpSkipGgmlNative=true -p:TensorSharpSkipMlxNative=true -o .\artifacts\single-file-model\publish
```

Copy the resulting `TensorSharp.Cli.exe` to an otherwise empty directory and run:

```powershell
.\TensorSharp.Cli.exe
```

It defaults to interactive chat, managed `cpu`, and 128 output tokens. The target
does not need the .NET SDK, a separately installed .NET runtime, CUDA, or a model
download. Native GGML is not included by this experiment; do not select a `ggml_*`
backend unless you separately provide its native libraries.

## One distributed file, not zero extraction

The .NET single-file host extracts bundled assemblies/content/native media
dependencies to its own cache. The CLI extracts the GGUF to
`%LOCALAPPDATA%\TensorSharp\BundledModels\<SHA256>\model.gguf` so TensorSharp's
existing file-based model loader can use it. SHA256 is verified on every launch;
concurrent first launches use independent temporary files and atomic promotion.
The cache persists between runs. Close the app before deleting its model cache.
Budget disk space for the executable, extracted model, and .NET bundle cache.

Normal CLI options remain available. `--help` does not extract the model;
`--model` or `--config` bypasses bundled defaults. For a one-shot response:

```powershell
'What is 2+2? Reply briefly.' | Set-Content -Encoding utf8 .\prompt.txt
.\TensorSharp.Cli.exe --input .\prompt.txt --max-tokens 32
```

## Tool-call limits for the tiny model

For Windows tool experiments, bound the number of calls and the output retained
per command. The 0.8B model can repeat tool calls instead of finishing; a prompt
alone does not guarantee reliable tool use.

```powershell
.\TensorSharp.Cli.exe --interactive --code-exec --code-exec-unconfined --skills-no-discovery --skills-max-rounds 4 --code-exec-max-output 1024 --max-tokens 256 --system-file 'D:\Projects\AI-ML\CSharp\TensorSharp\eng\single-file-model\powershell-instructions.txt'
```

On Windows these model-written commands have your account's filesystem/network
access. Only enable them for tasks you intend to allow. Use `/cancel` to stop an
active response. The round limit bounds a turn, not the total conversation.

Interactive shell calls display their bounded result under `[tool output]`.
This is the command evidence, not the model's paraphrase. For filename lists,
prefer `-File -Filter '*.md' | Select-Object -ExpandProperty Name`; add `-Recurse`
only for subfolders. A low output limit can truncate a complete listing.

Windows PowerShell's delayed object formatter now drains before the wrapper
terminates: `Select-Object Name` previously produced only a newline despite
exit 0. At the tool-round cap, another tool-only model response is explicitly
reported as unexecuted instead of silently appearing as a blank answer.

## Validation and limitations

The earlier 232 MB packaging-validation EXE contained synthetic bytes, not a
language model, and could not chat. The packaging guard now rejects that fixture
by checking the GGUF version and tensor/metadata counts, not just its magic bytes.
Header validation is not full model validation: a real generated reply is required.

The managed CPU attention stack-overflow regression is covered by
[CpuAttentionStackProbe](../validation/CpuAttentionStackProbe/README.md) and its
subprocess tests. Context-sized F16/F32 attention scores use pooled heap buffers,
not worker-stack allocations. The attention and worker-pool focused gate passed
34 tests without skips; the republished EXE also answered the arithmetic smoke
prompt. This does not establish the tiny model's tool-calling reliability.

The real checkpoint above was checksum-verified, published as one 811,867,728-byte
self-contained EXE, and run on managed CPU. The prompt "What is 2 + 2? Reply with
only the number." produced `4`, with exit code 0. No cuBLAS/GGML DLL was needed.
Clean-machine portability remains unverified. Runtime-created logs are not
distribution dependencies; copy only the EXE when checking a fresh directory.

Run the packaging regression checks (three rejected inputs plus optional real
model header acceptance):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\tests\single-file-model-validation.ps1 -ModelPath .\artifacts\single-file-model\source\Qwen_Qwen3.5-0.8B-Q4_K_M.gguf
```

Inspect the publish directory: there must be only the EXE for the one-file claim.
Test from a clean directory, without access to the original GGUF; verify a real
reply, a second launch using the cache, and that `--help` works without extraction.
Run on a clean Windows x64 machine before claiming fresh-machine portability.
Keep generated validation evidence under ignored `artifacts/` or `docs/validation/`.

This packages the existing CLI, including its transitive media dependencies and
skills; it is not a size-minimized inference runtime. Runtime trimming, NativeAOT,
direct-from-EXE memory mapping and GPU packaging are outside this experiment.
The EXE includes the full model weights: obey the model's redistribution license
and preserve all required license notices before sharing it.
