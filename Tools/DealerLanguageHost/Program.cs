using System.Text;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

internal sealed class SentenceAdvisor : IDisposable
{
    private static readonly string[] Labels = "A 2 3 4 5 6 7 8 9 10 J Q K HEART DIAMOND CLUB SPADE".Split(' ');
    private readonly InferenceSession model;
    private readonly SentencePieceTokenizer tokenizer;
    private readonly float[] center, neutral;
    private readonly float[][] linear, quadratic;

    internal SentenceAdvisor(string directory, string parameters)
    {
        using var sp = File.OpenRead(Path.Combine(directory, "sentencepiece.bpe.model"));
        tokenizer = SentencePieceTokenizer.Create(sp, false, false);
        using var options = new SessionOptions { IntraOpNumThreads = 3, InterOpNumThreads = 1 };
        model = new InferenceSession(Path.Combine(directory, "model.onnx"), options);
        using var r = new BinaryReader(File.OpenRead(parameters));
        int version = r.ReadInt32(), dimensions = r.ReadInt32(), outputs = r.ReadInt32();
        if (version != 2 || dimensions != 384 || outputs != Labels.Length + 1)
            throw new InvalidDataException("Unsupported calibration dimensions.");
        float[] Read(int length) => Enumerable.Range(0, length).Select(_ => r.ReadSingle()).ToArray();
        center = Read(dimensions);
        neutral = Read(dimensions);
        linear = new float[outputs][];
        quadratic = new float[outputs][];
        for (int i = 0; i < outputs; i++)
        {
            linear[i] = Read(dimensions);
            quadratic[i] = Read(dimensions * (dimensions + 1) / 2);
        }
        if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Incomplete calibration read.");
    }

    internal long[] Tokenize(string text)
    {
        // XLM-R reserves 0/1/2/3 for <s>/<pad></s>/<unk>; other SentencePiece IDs shift by one.
        var ids = tokenizer.EncodeToIds("query: " + text).Take(94).Select(i => i == 0 ? 3L : i + 1L);
        return ids.Prepend(0L).Append(2L).ToArray();
    }

    internal Dictionary<string,float> Predict(string text)
    {
        long[] ids = Tokenize(text);
        int[] shape = { 1, ids.Length };
        var feeds = model.InputMetadata.Keys.Select(key => NamedOnnxValue.CreateFromTensor(key,
            new DenseTensor<long>(key == "input_ids" ? ids :
                key == "attention_mask" ? Enumerable.Repeat(1L, ids.Length).ToArray() : new long[ids.Length], shape))).ToArray();
        using var result = model.Run(feeds);
        var tensor = result.First().AsTensor<float>();
        float[] v = new float[center.Length];
        for (int i = 0; i < ids.Length; i++)
            for (int j = 0; j < v.Length; j++) v[j] += tensor[0,i,j];
        Normalize(v);
        for (int j = 0; j < v.Length; j++) v[j] -= center[j];
        Normalize(v);
        var scores = new Dictionary<string,float> { ["NONE"] = Dot(v,neutral) };
        // A single trained classifier per card; no utterance store or nearest-example lookup.
        var cross = new float[quadratic[0].Length];
        int index = 0;
        for (int i = 0; i < v.Length; i++)
            for (int j = i; j < v.Length; j++) cross[index++] = v[i] * v[j];
        for (int i = 0; i < linear.Length; i++)
            scores[i < Labels.Length ? Labels[i] : "background"] = Dot(v, linear[i]) + Dot(cross, quadratic[i]);
        return scores;
    }

    private static float Dot(float[] a,float[] b)
    {
        float value = 0;
        for(int i=0;i<a.Length;i++) value += a[i]*b[i];
        return value;
    }
    private static void Normalize(float[] a)
    {
        float length = MathF.Sqrt(Dot(a,a));
        for(int i=0;i<a.Length;i++) a[i] /= length;
    }
    public void Dispose() => model.Dispose();
}

internal static class Program
{
    public static void Main(string[] args)
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        using var model = new SentenceAdvisor(args[0],args[1]);
        for (string line; (line = Console.ReadLine()) != null;)
        {
            string text = JsonSerializer.Deserialize<string>(line);
            object result = args.Contains("--tokens") ? model.Tokenize(text) : model.Predict(text);
            Console.WriteLine(JsonSerializer.Serialize(result));
        }
    }
}
