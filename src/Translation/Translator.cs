using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace Luobi.Translation;

// The two OPUS-MT Marian exports share this decoder layout. One instance owns
// one language direction. The caller serializes translation and disposal.
public sealed class Translator : IDisposable
{
    private const int Beams = 4, Heads = 8, HeadSize = 64, Hidden = Heads * HeadSize;
    private const int End = 0, Unknown = 1, Pad = 65000, MaxLength = 512;
    private readonly SentencePieceTokenizer tokenizer;
    private readonly bool toChinese;
    private readonly Dictionary<string,int> vocabulary;
    private readonly string[] pieces;
    private readonly InferenceSession encoder, decoder;
    private readonly string[] firstOutputs, cachedOutputs, firstKeys, cachedKeys;

    private static Stream OpenLexicon(string path) =>
        File.Exists(path + ".br") ? new BrotliStream(File.OpenRead(path + ".br"), CompressionMode.Decompress)
            : File.OpenRead(path);

    private static (SentencePieceTokenizer, Dictionary<string,int>, string[]) ReadLexicon(string directory)
    {
        using var source = OpenLexicon(Path.Combine(directory,"source.spm"));
        var tokenizer = SentencePieceTokenizer.Create(source,false,false);
        // Packaged vocabularies use the zero-based line number as Marian ID.
        // Source builds and older offline installations still carry JSON.
        string compact = Path.Combine(directory,"vocab.txt");
        if (File.Exists(compact) || File.Exists(compact + ".br"))
        {
            using var reader = new StreamReader(OpenLexicon(compact), new UTF8Encoding(false,true), false, 16384);
            var ordered = new string[Pad + 1];
            var lookup = new Dictionary<string,int>(ordered.Length, StringComparer.Ordinal);
            for (int id = 0; id < ordered.Length; id++)
            {
                if (reader.ReadLine() is not { Length: > 0 } piece || !lookup.TryAdd(piece,id))
                    throw new InvalidDataException();
                ordered[id] = piece;
            }
            if (reader.ReadLine() != null || ordered[End] != "</s>" ||
                ordered[Unknown] != "<unk>" || ordered[Pad] != "<pad>")
                throw new InvalidDataException();
            return (tokenizer, lookup, ordered);
        }
        using var vocab = File.OpenRead(Path.Combine(directory,"vocab.json"));
        var vocabulary = JsonSerializer.Deserialize<Dictionary<string,int>>(vocab) ?? throw new InvalidDataException();
        var pieces = new string[Pad + 1];
        if (vocabulary.Count != pieces.Length || vocabulary.GetValueOrDefault("<pad>") != Pad ||
            vocabulary.GetValueOrDefault("</s>",-1) != End || vocabulary.GetValueOrDefault("<unk>") != Unknown)
            throw new InvalidDataException();
        foreach (var (piece,id) in vocabulary)
        {
            if ((uint)id >= pieces.Length || pieces[id] != null) throw new InvalidDataException();
            pieces[id] = piece;
        }
        return (tokenizer, vocabulary, pieces);
    }

    public Translator(string directory)
    {
        toChinese = string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(directory)),
            "en-zh",StringComparison.OrdinalIgnoreCase);
        OrtEnv.Instance().DisableTelemetryEvents();
        using var options = new SessionOptions { IntraOpNumThreads = Math.Min(2,Environment.ProcessorCount) };
        // Typing produces intermittent work. Let the encoder and decoder workers
        // sleep between runs instead of spinning through the next pause.
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        // Read the independent tokenizer alongside native session creation on cold loads.
        var lexicon = Task.Run(() => ReadLexicon(directory));
        try
        {
            encoder = new InferenceSession(Path.Combine(directory,"encoder_model_quantized.onnx"),options);
            // The shared output projection is constant. Fold its dequantization once,
            // without building a second packed copy of the 65001 x 512 float table.
            options.AddSessionConfigEntry("session.disable_quant_qdq", "1");
            options.AddSessionConfigEntry("session.disable_prepacking", "1");
            // Decoder cache dimensions grow every step. Do not retain an arena
            // sized by the longest phrase while the user pauses to type.
            options.EnableCpuMemArena = false;
            decoder = new InferenceSession(Path.Combine(directory,"decoder_model_merged_quantized.onnx"),options);
            (tokenizer, vocabulary, pieces) = lexicon.GetAwaiter().GetResult();
            firstOutputs = decoder.OutputNames.ToArray();
            cachedOutputs = firstOutputs.Where(n => !n.Contains(".encoder.",StringComparison.Ordinal)).ToArray();
            static string[] CacheKeys(string[] outputs) => outputs.Skip(1)
                .Select(n => "past_key_values." + n["present.".Length..]).ToArray();
            firstKeys = CacheKeys(firstOutputs);
            cachedKeys = CacheKeys(cachedOutputs);
        }
        catch
        {
            decoder?.Dispose();
            encoder?.Dispose();
            // Finish outstanding file reads even when initialization fails. Preserve
            // the original exception if both the graph and lexicon are invalid.
            ((Task)lexicon).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            throw;
        }
    }

    public string Translate(string text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text)) return text;
        // SentencePiece IDs are local to source.spm. Marian's embedding table
        // instead uses the shared source/target vocabulary, indexed by piece.
        // The English model tends to repeat isolated words as dialogue. A
        // quoted phrase gives it an explicit end without inventing a sentence.
        text = text.Trim();
        bool quoted = toChinese && text.Length <= 48 && text.Count(char.IsWhiteSpace) <= 3 &&
            text.All(c => char.IsAsciiLetterOrDigit(c) || " ,.'-!?".Contains(c)) &&
            text.AsSpan(0,text.Length - 1).IndexOfAny('.','?','!') < 0;
        var words = tokenizer.EncodeToTokens(quoted ? "\"" + text + "\"" : text,out _);
        if (words.Count >= MaxLength)
            throw new ArgumentException("The source exceeds 511 tokens. Split it into shorter passages.",nameof(text));
        var ids = new long[words.Count + 1];
        for (int i = 0; i < words.Count; i++)
            ids[i] = vocabulary.GetValueOrDefault(words[i].Value,Unknown);
        ids[^1] = End;
        using var run = new RunOptions { LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_FATAL };
        using var cancel = token.Register(() => run.Terminate = true);
        try
        {
            using var input = OrtValue.CreateTensorValueFromMemory(ids,[1,ids.Length]);
            using var mask = OrtValue.CreateTensorValueFromMemory(Enumerable.Repeat(1L,ids.Length).ToArray(),[1,ids.Length]);
            using var encoded = encoder.Run(run, new Dictionary<string,OrtValue>
            {
                ["input_ids"] = input, ["attention_mask"] = mask
            }, encoder.OutputNames);
            var result = Decode(encoded.First(),ids.Length,quoted,run,token);
            token.ThrowIfCancellationRequested();
            if (!toChinese) return result;
            if (quoted) result = RemoveRepeatedPhrase(text,result);
            return ChinesePunctuation(result,text[^1]);
        }
        catch (OnnxRuntimeException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
    }

    private static string RemoveRepeatedPhrase(string source, string translation)
    {
        // Only collapse identical comma-separated copies of the entire phrase.
        // An intentional repetition in the input must survive translation.
        string body = translation.TrimEnd('。','!','?','！','？','.');
        var parts = body.Split([',','，'],StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts[0].Length == 0 || !parts.All(part => part == parts[0])) return translation;
        var words = source.Split([' ',',','.','!','?'],StringSplitOptions.RemoveEmptyEntries);
        return words.Distinct(StringComparer.OrdinalIgnoreCase).Count() == words.Length
            ? parts[0] + translation[body.Length..] : translation;
    }

    private static string ChinesePunctuation(string translation, char ending)
    {
        static bool Han(char c) => c is >= '\u3400' and <= '\u9fff';
        static char Wide(char c) => c switch
        {
            ',' => '，', '.' => '。', '!' => '！', '?' => '？', ':' => '：', ';' => '；', _ => c
        };
        var result = new StringBuilder();
        foreach (char c in translation)
        {
            if (result.Length > 0 && c == ' ' && "，。！？：；、".Contains(result[^1])) continue;
            if (result.Length > 0 && result[^1] == ' ' && "，。！？：；、,.!?:;".Contains(c)) result.Length--;
            result.Append(result.Length > 0 && Han(result[^1]) ? Wide(c) : c);
        }
        if (result.Length > 0 && Han(result[^1]) && ending is '.' or '!' or '?') result.Append(Wide(ending));
        return result.ToString();
    }

    private string Decode(OrtValue encoded, int length, bool quoted, RunOptions run, CancellationToken token)
    {
        var inputs = new Dictionary<string,OrtValue>();
        try
        {
            var ids = Enumerable.Repeat((long)Pad,Beams).ToArray();
            var cached = new bool[1];
            inputs["input_ids"] = OrtValue.CreateTensorValueFromMemory(ids,[Beams,1]);
            inputs["use_cache_branch"] = OrtValue.CreateTensorValueFromMemory(cached,[1]);
            inputs["encoder_attention_mask"] = OrtValue.CreateTensorValueFromMemory(
                Enumerable.Repeat(1L,Beams * length).ToArray(),[Beams,length]);
            var hidden = inputs["encoder_hidden_states"] = Allocate(Beams,length,Hidden);
            var state = encoded.GetTensorDataAsSpan<float>();
            for (int i = 0; i < Beams; i++) state.CopyTo(hidden.GetTensorMutableDataAsSpan<float>()[(i * state.Length)..]);
            foreach (string name in decoder.InputNames)
                if (name.StartsWith("past_key_values.",StringComparison.Ordinal))
                    inputs[name] = Allocate(Beams,Heads,0,HeadSize);

            var beams = new Beam[Beams];
            beams[0] = new Beam("",0);
            Beam? best = null;
            int completed = 0;
            var parents = new int[Beams];
            int limit = Math.Min(MaxLength, 4 * length + 32);
            for (int step = 0; step < limit; step++)
            {
                token.ThrowIfCancellationRequested();
                string[] names = cached[0] ? cachedOutputs : firstOutputs;
                string[] keys = cached[0] ? cachedKeys : firstKeys;
                using var predictions = decoder.Run(run,inputs,names);
                var output = predictions.ToArray();
                var candidates = Rank(output[0].GetTensorMutableDataAsSpan<float>(),beams,step == 0 ? 1 : Beams);
                var next = new Beam[Beams];
                int count = 0;
                for (int i = 0; i < candidates.Length && count < Beams; i++)
                {
                    var choice = candidates[i];
                    var prefix = beams[choice.Parent].Text;
                    string text = choice.Id == End ? prefix : prefix + pieces[choice.Id];
                    string phrase = quoted ? text.Trim('▁') : text;
                    bool closed = quoted && phrase.Length > 2 &&
                        (phrase[0],phrase[^1]) is ('"','"') or ('(',')') or ('“','”');
                    if (choice.Id == End || closed)
                    {
                        if (!closed && (i >= Beams || text.Trim('▁').Length == 0)) continue;
                        completed++;
                        double score = choice.Score / (step + 1);
                        if (best == null || score > best.Value.Score) best = new Beam(closed ? phrase[1..^1] : text,score);
                        continue;
                    }
                    parents[count] = choice.Parent;
                    ids[count] = choice.Id;
                    next[count++] = new Beam(text,choice.Score);
                }
                if (count != Beams) break;
                beams = next;
                if (completed >= Beams && best is { } final && final.Score >= beams[0].Score / (step + 1)) break;

                // Encoder key/value tensors never change. The self-attention
                // cache follows each surviving beam's parent, including forks.
                for (int i = 1; i < names.Length; i++)
                {
                    string key = keys[i - 1];
                    var values = output[i].GetTensorDataAsSpan<float>();
                    int stride = values.Length / Beams;
                    inputs[key].Dispose();
                    var reordered = inputs[key] = Allocate(Beams,Heads,stride / Hidden,HeadSize);
                    var target = reordered.GetTensorMutableDataAsSpan<float>();
                    for (int j = 0; j < Beams; j++)
                        values.Slice(parents[j] * stride,stride).CopyTo(target[(j * stride)..]);
                }
                cached[0] = true;
            }
            string? translation = best?.Text.Replace('▁',' ').Trim();
            return !string.IsNullOrEmpty(translation) ? translation :
                throw new InvalidDataException("No complete translation was generated.");
        }
        finally
        {
            foreach (var input in inputs.Values) input.Dispose();
        }
    }

    private static OrtValue Allocate(params long[] shape) =>
        OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance,TensorElementType.Float,shape);

    private readonly record struct Beam(string Text,double Score);
    private readonly record struct Candidate(int Id,int Parent,double Score);

    private static Candidate[] Rank(Span<float> logits, Beam[] beams, int active)
    {
        // Compare normalized log probabilities across beams, not raw logits.
        // Keep twice the beam width so EOS endings can be removed safely.
        var candidates = new Candidate[2 * Beams * active];
        const int block = 512;
        Span<float> maxima = stackalloc float[(Pad + block - 1) / block];
        for (int i = 0; i < active; i++)
        {
            var row = logits.Slice(i * (Pad + 1),Pad);
            row[Unknown] = float.NegativeInfinity;
            TensorPrimitives.Subtract(row,TensorPrimitives.Max(row),row);
            TensorPrimitives.Exp(row,row);
            double score = beams[i].Score - Math.Log(TensorPrimitives.Sum(row));
            // Each pick only changes one block. Search blocks in original ID
            // order so equal probabilities still prefer the lowest token ID.
            for (int b = 0; b < maxima.Length; b++)
                maxima[b] = TensorPrimitives.Max(row.Slice(b * block, Math.Min(block, Pad - b * block)));
            for (int j = 0; j < 2 * Beams; j++)
            {
                int b = TensorPrimitives.IndexOfMax(maxima);
                int start = b * block;
                var slice = row.Slice(start, Math.Min(block, Pad - start));
                int id = start + TensorPrimitives.IndexOfMax(slice);
                candidates[i * 2 * Beams + j] = new Candidate(id,i,score + Math.Log(row[id]));
                row[id] = 0;
                maxima[b] = TensorPrimitives.Max(slice);
            }
        }
        Array.Sort(candidates,static (a,b) => b.Score.CompareTo(a.Score));
        return candidates;
    }

    public void Dispose()
    {
        decoder.Dispose();
        encoder.Dispose();
    }
}
