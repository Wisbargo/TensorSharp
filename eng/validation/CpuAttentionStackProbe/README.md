# Managed attention stack regression probe

Calls the production F16/F32 grouped decode-attention kernels with synthetic
tensors on a 512 KiB thread, matching the CPU worker stack budget. This isolates
fatal stack overflows in a child process rather than crashing the test host.
No model weights, GPU or native GGML are required.

```powershell
dotnet build .\eng\validation\CpuAttentionStackProbe\CpuAttentionStackProbe.csproj -c Release -p:TensorSharpSkipGgmlNative=true -p:TensorSharpSkipMlxNative=true
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:TS_CPU_THREADS = '2'
dotnet .\eng\validation\CpuAttentionStackProbe\bin\Release\net10.0\CpuAttentionStackProbe.dll f16-parallel 65536
```

Modes: `f16-serial`, `f16-parallel`, `f32-serial`, `f32-parallel`. For F32,
processor count 1 forces serial execution; count 2 with two KV heads tests
unsplit parallel execution; count 8 tests split-K execution. F16 does not split K.
The parent test sets these overrides only for its child process.

Zero Q/K gives uniform attention. V differs by head and dimension, with poisoned
rows beyond the attended sequence. Eight repeated calls check the expected
mean and correct cache stride without treating process survival alone as proof.
`InferenceWeb.Tests/CpuAttentionStackTests.cs` runs these cases through a project
reference so the probe is rebuilt with the tested production assembly.

Before the fix, `f16-serial 32768` terminated with `Stack overflow` in
`AttentionDecodePureCSF16`: group 4 multiplied by 32,768 float scores needs
512 KiB, leaving no stack space for frames. Context-sized scratch now uses
pooled arrays in both F16 and F32, including split-K chunks.
