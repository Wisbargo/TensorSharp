using TensorSharp;
using TensorSharp.Cpu;
using TensorSharp.Models;
using TensorSharp.Runtime;

// Separate process: a stack overflow must fail this probe, not kill the test host.
// No model weights/GPU/native library are needed; invoke the production kernel.
string mode = args.FirstOrDefault() ?? "f16-serial";
bool f16 = mode.StartsWith("f16", StringComparison.Ordinal);
int kvHeads = mode.EndsWith("parallel", StringComparison.Ordinal) ? 2 : 1;
const int group = 4;
const int dim = 8;
int length = args.Length > 1 ? int.Parse(args[1]) : 32768;
Exception? failure = null;
var thread = new Thread(() =>
{
    string path = Path.Combine(Path.GetTempPath(), "attention-stack-" + Guid.NewGuid().ToString("N") + ".gguf");
    try
    {
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write(0x46554747u);
            writer.Write(3u);
            writer.Write(0ul);
            writer.Write(0ul);
        }
        using var model = new ProbeModel(path);
        var allocator = new CpuAllocator(BlasEnum.DotNet);
        using var q = new Tensor(allocator, DType.Float32, kvHeads * group, dim);
        using var k = new Tensor(allocator, f16 ? DType.Float16 : DType.Float32, kvHeads, length + 3, dim);
        using var v = new Tensor(allocator, f16 ? DType.Float16 : DType.Float32, kvHeads, length + 3, dim);
        using var output = new Tensor(allocator, DType.Float32, kvHeads * group, dim);
        q.SetElementsAsFloat(new float[kvHeads * group * dim]);
        SetValues(k, new float[kvHeads * (length + 3) * dim]);
        var values = new float[kvHeads * (length + 3) * dim];
        for (int h = 0; h < kvHeads; h++)
            for (int t = 0; t < length + 3; t++)
                for (int d = 0; d < dim; d++)
                    values[(h * (length + 3) + t) * dim + d] = t < length ? h + d * 0.25f : 999;
        SetValues(v, values);
        for (int repeat = 0; repeat < 8; repeat++)
        {
            model.Decode(q, k, v, output, kvHeads * group, kvHeads, dim, length);
            float[] actual = output.GetElementsAsFloat(kvHeads * group * dim);
            for (int h = 0; h < kvHeads * group; h++)
                for (int d = 0; d < dim; d++)
                    if (Math.Abs(actual[h * dim + d] - (h / group + d * 0.25f)) > 0.002f)
                        throw new Exception($"Incorrect attention output at head {h}, dim {d}: {actual[h * dim + d]}");
        }
        Console.WriteLine($"PASS {mode} length={length}: bounded-stack attention and numerical output");
    }
    catch (Exception ex) { failure = ex; }
    finally { File.Delete(path); }
}, 512 * 1024);
thread.Start();
thread.Join();
if (failure != null) throw failure;

static void SetValues(Tensor tensor, float[] values)
{
    if (tensor.ElementType == DType.Float32) tensor.SetElementsAsFloat(values);
    else
    {
        short[] bits = Array.ConvertAll(values, value => BitConverter.HalfToInt16Bits((System.Half)value));
        System.Runtime.InteropServices.Marshal.Copy(bits, 0, TensorComputePrimitives.GetStoragePointer(tensor), bits.Length);
    }
}

sealed class ProbeModel(string path) : ModelBase(path, BackendType.Cpu)
{
    public void Decode(Tensor q, Tensor k, Tensor v, Tensor result, int heads, int kvHeads, int dim, int length)
        => AttentionDecodePureCS(q, k, v, result, heads, kvHeads, dim, length, 1 / MathF.Sqrt(dim));
    protected override float[] ForwardCore(int[] tokens) => throw new NotSupportedException();
    protected override void ResetKVCacheCore() { }
}
