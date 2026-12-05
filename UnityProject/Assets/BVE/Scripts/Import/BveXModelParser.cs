using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>Clean-room reader for the text DirectX .x mesh subset used by scenery.</summary>
[Serializable]
public sealed class BveXVector3
{
    public float X, Y, Z;
}

[Serializable]
public sealed class BveXVector2
{
    public float U, V;
}

[Serializable]
public sealed class BveXMaterial
{
    public string Name;
    public float Red, Green, Blue, Alpha;
    public float Power;
    public float SpecularRed, SpecularGreen, SpecularBlue;
    public float EmissiveRed, EmissiveGreen, EmissiveBlue;
    public string TextureFilename;
}

[Serializable]
public sealed class BveXMesh
{
    public string Name;
    public List<BveXVector3> Vertices = new List<BveXVector3>();
    public List<int[]> Faces = new List<int[]>();
    public List<int[]> Triangles = new List<int[]>();
    public List<BveXVector3> Normals = new List<BveXVector3>();
    public List<int[]> FaceNormals = new List<int[]>();
    public List<BveXVector2> TextureCoordinates = new List<BveXVector2>();
    public List<int> FaceMaterialIndices = new List<int>();
    public List<BveXMaterial> Materials = new List<BveXMaterial>();
}

[Serializable]
public sealed class BveXModel
{
    public string Header;
    public List<BveXMesh> Meshes = new List<BveXMesh>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Parses text-mode DirectX .x Mesh, MeshNormals, MeshTextureCoords and
/// MeshMaterialList blocks. Binary/compressed .x, skinning, animation and
/// unsupported template payloads are deliberately rejected or skipped with diagnostics.
/// </summary>
public static class BveXModelParser
{
    private const int MaxTokens = 2000000;
    private const int MaxVertices = 1000000;
    private const int MaxFaces = 1000000;
    private const int MaxFaceVertices = 4096;

    private sealed class Token
    {
        public string Value;
        public int Line;
    }

    public static BveXModel Parse(string text)
    {
        var model = new BveXModel();
        if (string.IsNullOrEmpty(text))
        {
            model.Diagnostics.Add("Xモデルファイルが空です。");
            return model;
        }

        string trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (!trimmed.StartsWith("xof ", StringComparison.OrdinalIgnoreCase))
        {
            model.Diagnostics.Add("DirectX .x ヘッダーがありません。");
            return model;
        }

        int headerEnd = trimmed.IndexOfAny(new[] { '\r', '\n' });
        model.Header = headerEnd < 0 ? trimmed : trimmed.Substring(0, headerEnd).Trim();
        if (model.Header.IndexOf("txt", StringComparison.OrdinalIgnoreCase) < 0)
        {
            model.Diagnostics.Add("バイナリまたは圧縮形式の .x は未対応です。テキスト形式のみ読み込めます。");
            return model;
        }

        List<Token> tokens;
        string tokenError;
        if (!TryTokenize(trimmed, out tokens, out tokenError))
        {
            model.Diagnostics.Add(tokenError);
            return model;
        }

        for (int i = 0; i < tokens.Count; i++)
        {
            // Template declarations describe schemas, not instances. Skip their
            // complete balanced body so a template named Mesh is not mistaken
            // for a scenery mesh object.
            if (Is(tokens[i], "template"))
            {
                int templateOpen = FindNext(tokens, i + 1, "{");
                if (templateOpen < 0)
                {
                    model.Diagnostics.Add(At(tokens, i, "template 宣言の開始括弧がありません。"));
                    return model;
                }
                int afterTemplate = SkipBlock(tokens, templateOpen);
                if (afterTemplate < 0)
                {
                    model.Diagnostics.Add(At(tokens, templateOpen, "template 宣言が閉じていません。"));
                    return model;
                }
                i = afterTemplate - 1;
                continue;
            }
            if (!Is(tokens[i], "Mesh")) continue;
            BveXMesh mesh;
            int next;
            string diagnostic;
            if (!TryParseMesh(tokens, i, out mesh, out next, out diagnostic))
            {
                model.Diagnostics.Add(diagnostic);
                return model;
            }
            model.Meshes.Add(mesh);
            i = next - 1;
        }

        if (model.Meshes.Count == 0)
            model.Diagnostics.Add("対応する Mesh ブロックが見つかりません。");
        model.IsValid = model.Meshes.Count > 0 && model.Diagnostics.Count == 0;
        return model;
    }

    private static bool TryParseMesh(List<Token> t, int start,
        out BveXMesh mesh, out int next, out string diagnostic)
    {
        mesh = new BveXMesh();
        next = start + 1;
        diagnostic = string.Empty;
        int p = start + 1;
        if (p < t.Count && !Is(t[p], "{")) mesh.Name = t[p++].Value;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, start, "Mesh の開始括弧がありません。");
            return false;
        }

        int vertexCount;
        if (!ReadCount(t, ref p, MaxVertices, out vertexCount))
        {
            diagnostic = At(t, p, "Mesh の頂点数が不正です。");
            return false;
        }

        for (int i = 0; i < vertexCount; i++)
        {
            float x, y, z;
            if (!ReadFloat(t, ref p, out x) || !ReadFloat(t, ref p, out y) ||
                !ReadFloat(t, ref p, out z))
            {
                diagnostic = At(t, p, "Mesh の頂点座標が不足または不正です。");
                return false;
            }
            mesh.Vertices.Add(new BveXVector3 { X = x, Y = y, Z = z });
        }

        int faceCount;
        if (!ReadCount(t, ref p, MaxFaces, out faceCount))
        {
            diagnostic = At(t, p, "Mesh の面数が不正です。");
            return false;
        }

        for (int i = 0; i < faceCount; i++)
        {
            int count;
            if (!ReadCount(t, ref p, MaxFaceVertices, out count) || count < 3)
            {
                diagnostic = At(t, p, "Mesh の面頂点数が不正です。");
                return false;
            }
            var face = new int[count];
            for (int j = 0; j < count; j++)
            {
                int index;
                if (!ReadInteger(t, ref p, out index) ||
                    index < 0 || index >= mesh.Vertices.Count)
                {
                    diagnostic = At(t, p, "Mesh の頂点インデックスが範囲外です。");
                    return false;
                }
                face[j] = index;
            }
            mesh.Faces.Add(face);
            for (int j = 1; j + 1 < count; j++)
                mesh.Triangles.Add(new[] { face[0], face[j], face[j + 1] });
        }

        bool closed = false;
        while (p < t.Count)
        {
            SkipSeparators(t, ref p);
            if (Consume(t, ref p, "}"))
            {
                closed = true;
                break;
            }
            if (Is(t[p], "MeshNormals"))
            {
                if (!ParseNormals(t, ref p, mesh, out diagnostic)) return false;
            }
            else if (Is(t[p], "MeshTextureCoords"))
            {
                if (!ParseTextureCoordinates(t, ref p, mesh, out diagnostic)) return false;
            }
            else if (Is(t[p], "MeshMaterialList"))
            {
                if (!ParseMaterialList(t, ref p, mesh, out diagnostic)) return false;
            }
            else
            {
                // Skip a balanced template/object block without interpreting it.
                int open = FindNext(t, p, "{");
                if (open < 0)
                {
                    diagnostic = At(t, p, "Mesh 内の未対応ブロックを読み飛ばせません。");
                    return false;
                }
                p = SkipBlock(t, open);
                if (p < 0)
                {
                    diagnostic = At(t, open, "Mesh 内ブロックの括弧が閉じていません。");
                    return false;
                }
            }
        }

        if (!closed)
        {
            diagnostic = At(t, p, "Mesh ブロックが閉じていません。");
            return false;
        }
        if (mesh.Normals.Count > 0 && mesh.FaceNormals.Count != mesh.Faces.Count)
        {
            diagnostic = At(t, p, "MeshNormals の面数が Mesh と一致しません。");
            return false;
        }
        if (mesh.FaceNormals.Count > 0)
        {
            for (int i = 0; i < mesh.Faces.Count; i++)
            {
                if (mesh.FaceNormals[i].Length != mesh.Faces[i].Length)
                {
                    diagnostic = At(t, p, "MeshNormals の面頂点数が Mesh と一致しません。");
                    return false;
                }
            }
        }
        if (mesh.TextureCoordinates.Count > 0 &&
            mesh.TextureCoordinates.Count != mesh.Vertices.Count)
        {
            diagnostic = At(t, p, "MeshTextureCoords の数が頂点数と一致しません。");
            return false;
        }
        next = p;
        return true;
    }

    private static bool ParseNormals(List<Token> t, ref int p,
        BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshNormals の開始括弧がありません。");
            return false;
        }
        int count;
        if (!ReadCount(t, ref p, MaxVertices, out count))
        {
            diagnostic = At(t, p, "法線数が不正です。");
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            float x, y, z;
            if (!ReadFloat(t, ref p, out x) || !ReadFloat(t, ref p, out y) ||
                !ReadFloat(t, ref p, out z))
            {
                diagnostic = At(t, p, "法線ベクトルが不正です。");
                return false;
            }
            mesh.Normals.Add(new BveXVector3 { X = x, Y = y, Z = z });
        }
        int faceCount;
        if (!ReadCount(t, ref p, MaxFaces, out faceCount))
        {
            diagnostic = At(t, p, "法線面数が不正です。");
            return false;
        }
        for (int i = 0; i < faceCount; i++)
        {
            int n;
            if (!ReadCount(t, ref p, MaxFaceVertices, out n) || n < 3)
            {
                diagnostic = At(t, p, "法線面の頂点数が不正です。");
                return false;
            }
            var face = new int[n];
            for (int j = 0; j < n; j++)
            {
                int index;
                if (!ReadInteger(t, ref p, out index) || index < 0 || index >= count)
                {
                    diagnostic = At(t, p, "法線インデックスが範囲外です。");
                    return false;
                }
                face[j] = index;
            }
            mesh.FaceNormals.Add(face);
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshNormals が閉じていません。");
            return false;
        }
        return true;
    }

    private static bool ParseTextureCoordinates(List<Token> t, ref int p,
        BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshTextureCoords の開始括弧がありません。");
            return false;
        }
        int count;
        if (!ReadCount(t, ref p, MaxVertices, out count))
        {
            diagnostic = At(t, p, "テクスチャ座標数が不正です。");
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            float u, v;
            if (!ReadFloat(t, ref p, out u) || !ReadFloat(t, ref p, out v))
            {
                diagnostic = At(t, p, "テクスチャ座標が不正です。");
                return false;
            }
            mesh.TextureCoordinates.Add(new BveXVector2 { U = u, V = v });
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshTextureCoords が閉じていません。");
            return false;
        }
        return true;
    }

    private static bool ParseMaterialList(List<Token> t, ref int p,
        BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshMaterialList の開始括弧がありません。");
            return false;
        }
        int materialCount, faceCount;
        if (!ReadCount(t, ref p, 65536, out materialCount) ||
            !ReadCount(t, ref p, MaxFaces, out faceCount))
        {
            diagnostic = At(t, p, "材質数または面材質数が不正です。");
            return false;
        }
        for (int i = 0; i < faceCount; i++)
        {
            int index;
            if (!ReadInteger(t, ref p, out index) || index < 0 || index >= materialCount)
            {
                diagnostic = At(t, p, "面材質インデックスが範囲外です。");
                return false;
            }
            mesh.FaceMaterialIndices.Add(index);
        }

        while (mesh.Materials.Count < materialCount)
        {
            SkipSeparators(t, ref p);
            if (p >= t.Count || !Is(t[p], "Material"))
            {
                diagnostic = At(t, p, "材質定義が不足しています。");
                return false;
            }
            BveXMaterial material;
            if (!ParseMaterial(t, ref p, out material, out diagnostic)) return false;
            mesh.Materials.Add(material);
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshMaterialList が閉じていません。");
            return false;
        }
        if (faceCount != mesh.Faces.Count)
        {
            diagnostic = At(t, p, "面材質数が Mesh の面数と一致しません。");
            return false;
        }
        return true;
    }

    private static bool ParseMaterial(List<Token> t, ref int p,
        out BveXMaterial material, out string diagnostic)
    {
        material = new BveXMaterial();
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) material.Name = t[p++].Value;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "Material の開始括弧がありません。");
            return false;
        }
        float[] values = new float[11];
        for (int i = 0; i < values.Length; i++)
        {
            if (!ReadFloat(t, ref p, out values[i]))
            {
                diagnostic = At(t, p, "Material の数値定義が不足しています。");
                return false;
            }
        }
        material.Red = values[0]; material.Green = values[1];
        material.Blue = values[2]; material.Alpha = values[3];
        material.Power = values[4];
        material.SpecularRed = values[5]; material.SpecularGreen = values[6];
        material.SpecularBlue = values[7];
        material.EmissiveRed = values[8]; material.EmissiveGreen = values[9];
        material.EmissiveBlue = values[10];

        SkipSeparators(t, ref p);
        if (p < t.Count && Is(t[p], "TextureFilename"))
        {
            p++;
            if (p < t.Count && !Is(t[p], "{")) p++;
            if (!Consume(t, ref p, "{") || p >= t.Count)
            {
                diagnostic = At(t, p, "TextureFilename の定義が不正です。");
                return false;
            }
            material.TextureFilename = t[p++].Value;
            if (!Consume(t, ref p, "}"))
            {
                diagnostic = At(t, p, "TextureFilename が閉じていません。");
                return false;
            }
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "Material が閉じていません。");
            return false;
        }
        return true;
    }

    private static bool TryTokenize(string text, out List<Token> tokens, out string diagnostic)
    {
        tokens = new List<Token>();
        diagnostic = string.Empty;
        int line = 1;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c == '\n') { line++; i++; continue; }
            if (char.IsWhiteSpace(c) || c == ';' || c == ',') { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                bool closed = false;
                while (i + 1 < text.Length)
                {
                    if (text[i] == '\n') line++;
                    if (text[i] == '*' && text[i + 1] == '/') { i += 2; closed = true; break; }
                    i++;
                }
                if (!closed) { diagnostic = "行 " + line + ": コメントが閉じていません。"; return false; }
                continue;
            }
            if (c == '{' || c == '}')
            {
                tokens.Add(new Token { Value = c.ToString(), Line = line });
                i++;
            }
            else if (c == '"')
            {
                int tokenLine = line;
                i++;
                var value = new System.Text.StringBuilder();
                bool closed = false;
                while (i < text.Length)
                {
                    if (text[i] == '\n') line++;
                    if (text[i] == '"') { i++; closed = true; break; }
                    value.Append(text[i++]);
                }
                if (!closed) { diagnostic = "行 " + tokenLine + ": 文字列が閉じていません。"; return false; }
                tokens.Add(new Token { Value = value.ToString(), Line = tokenLine });
            }
            else
            {
                int tokenLine = line;
                int begin = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) &&
                    text[i] != ';' && text[i] != ',' && text[i] != '{' && text[i] != '}' &&
                    text[i] != '"')
                {
                    if (text[i] == '/' && i + 1 < text.Length &&
                        (text[i + 1] == '/' || text[i + 1] == '*')) break;
                    i++;
                }
                if (i == begin) { diagnostic = "行 " + line + ": 不明なトークンです。"; return false; }
                tokens.Add(new Token { Value = text.Substring(begin, i - begin), Line = tokenLine });
            }
            if (tokens.Count > MaxTokens)
            {
                diagnostic = "Xモデルのトークン数が上限を超えています。";
                return false;
            }
        }
        return true;
    }

    private static bool ReadCount(List<Token> t, ref int p, int maximum, out int value)
    {
        value = 0;
        int parsed;
        if (!ReadInteger(t, ref p, out parsed) || parsed < 0 || parsed > maximum) return false;
        value = parsed;
        return true;
    }

    private static bool ReadInteger(List<Token> t, ref int p, out int value)
    {
        value = 0;
        SkipSeparators(t, ref p);
        if (p >= t.Count || !int.TryParse(t[p].Value, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out value)) return false;
        p++;
        return true;
    }

    private static bool ReadFloat(List<Token> t, ref int p, out float value)
    {
        value = 0f;
        SkipSeparators(t, ref p);
        if (p >= t.Count || !float.TryParse(t[p].Value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out value) ||
            float.IsNaN(value) || float.IsInfinity(value)) return false;
        p++;
        return true;
    }

    private static void SkipSeparators(List<Token> t, ref int p)
    {
        // Delimiters are removed by tokenizer; this method documents intentional no-op.
    }

    private static bool Consume(List<Token> t, ref int p, string value)
    {
        if (p >= t.Count || !Is(t[p], value)) return false;
        p++;
        return true;
    }

    private static bool Is(Token token, string value)
    {
        return token != null && string.Equals(token.Value, value,
            StringComparison.OrdinalIgnoreCase);
    }

    private static int FindNext(List<Token> t, int p, string value)
    {
        for (int i = p; i < t.Count; i++) if (Is(t[i], value)) return i;
        return -1;
    }

    private static int SkipBlock(List<Token> t, int open)
    {
        int depth = 0;
        for (int i = open; i < t.Count; i++)
        {
            if (Is(t[i], "{")) depth++;
            else if (Is(t[i], "}"))
            {
                depth--;
                if (depth == 0) return i + 1;
            }
        }
        return -1;
    }

    private static string At(List<Token> t, int index, string message)
    {
        int line = index >= 0 && index < t.Count ? t[index].Line : 0;
        return (line > 0 ? "行 " + line + ": " : string.Empty) + message;
    }
}
