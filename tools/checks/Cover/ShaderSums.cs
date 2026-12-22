using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Labyrinth.Checks
{
    // Reads the plain sums out of a shader and works them out, so that a check
    // can hold their twin in C# to the very text the graphics card gets. Knows
    // numbers, + - * /, a few functions and values given by name. No vectors.
    internal sealed class ShaderSums
    {
        readonly Dictionary<string, (string[] Names, string Body)> sums = new Dictionary<string, (string[], string)>();

        public ShaderSums(string text)
        {
            text = Regex.Replace(text, @"//.*", "");
            foreach (Match m in Regex.Matches(text, @"\bfloat (\w+)\(([^)]*)\)\s*\{([^}]*)\}"))
                sums[m.Groups[1].Value] = (Array.ConvertAll(m.Groups[2].Value.Split(','), a => a.Trim().Split(' ')[^1]), m.Groups[3].Value);
        }

        // Values in the order of the shader's own parameters. A mottle is a
        // dictionary of its parts.
        public float Of(string name, params object[] values)
        {
            if (!sums.TryGetValue(name, out var sum)) throw new InvalidOperationException($"The shader has no sum called {name}");
            if (sum.Names.Length != values.Length) throw new InvalidOperationException($"{name} takes {sum.Names.Length} values in the shader");
            var known = new Dictionary<string, object>();
            for (int i = 0; i < values.Length; i++) known[sum.Names[i]] = values[i];
            foreach (string line in sum.Body.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("return ", StringComparison.Ordinal)) return new Reader(this, known, line.Substring(7)).Whole();
                var set = Regex.Match(line, @"^(?:float )?(\w+) = (.*)$", RegexOptions.Singleline);
                if (!set.Success) throw new InvalidOperationException($"Cannot read \"{line}\" in {name}");
                known[set.Groups[1].Value] = new Reader(this, known, set.Groups[2].Value).Whole();
            }
            throw new InvalidOperationException($"{name} returns nothing");
        }

        sealed class Reader
        {
            readonly ShaderSums all;
            readonly Dictionary<string, object> known;
            readonly MatchCollection words;
            int at;

            public Reader(ShaderSums all, Dictionary<string, object> known, string text)
            {
                this.all = all; this.known = known;
                words = Regex.Matches(text, @"\d*\.?\d+|\w+|[-+*/(),.]");
            }

            string Next => at < words.Count ? words[at].Value : "";
            bool Take(string word) { if (Next != word) return false; at++; return true; }
            void Need(string word) { if (!Take(word)) throw new InvalidOperationException($"Expected \"{word}\" before \"{Next}\" in a shader sum"); }

            public float Whole()
            {
                float v = Sum();
                return at == words.Count ? v : throw new InvalidOperationException($"Cannot read on from \"{Next}\" in a shader sum");
            }

            float Sum()
            {
                float v = Product();
                while (true) if (Take("+")) v += Product(); else if (Take("-")) v -= Product(); else return v;
            }

            float Product()
            {
                float v = One();
                while (true) if (Take("*")) v *= One(); else if (Take("/")) v /= One(); else return v;
            }

            float One()
            {
                if (Take("-")) return -One();
                if (Take("(")) { float v = Sum(); Need(")"); return v; }
                string word = Next; at++;
                if (float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)) return number;
                if (Take(".")) { string part = Next; at++; return ((Dictionary<string, float>)known[word])[part]; }
                if (!Take("(")) return Convert.ToSingle(known[word], CultureInfo.InvariantCulture);
                var given = new List<object>();
                do given.Add(known.TryGetValue(Next, out var whole) && whole is Dictionary<string, float> && words[at + 1].Value != "." ? Skip(whole) : Sum());
                while (Take(","));
                Need(")");
                float A(int i) => (float)given[i];
                float Unit(float x) => Math.Clamp(x, 0, 1);
                switch (word)
                {
                    case "saturate": return Unit(A(0));
                    case "sin": return MathF.Sin(A(0));
                    case "min": return MathF.Min(A(0), A(1));
                    case "max": return MathF.Max(A(0), A(1));
                    case "lerp": return A(0) + (A(1) - A(0)) * A(2);
                    case "smoothstep": { float t = Unit((A(2) - A(0)) / (A(1) - A(0))); return t * t * (3 - 2 * t); }
                    default: return all.Of(word, given.ToArray());
                }
            }

            object Skip(object whole) { at++; return whole; }
        }
    }
}
