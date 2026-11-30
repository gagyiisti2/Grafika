using Silk.NET.Maths;
using Silk.NET.OpenGL;
using System.Globalization;

namespace Objects
{
    internal class ObjResourceReader
    {
        /// Egy lap egy csucsa -> csucs index + normal index (1-tol szamozva)
        /// Normalindex : 0 -> nincs megadva
        private readonly record struct ObjFaceVertex(int VertexIndex, int NormalIndex);
        private static readonly char[] WhiteSpace = [' ', '\t'];


        /// GPU-ra toltott objektumot keszit egy resourcebol
        public static GlObject CreateObjectFromResource(GL Gl, string resourceName, float[] color)
        {
            ReadObjData(resourceName, out var objVertices, out var objNormals, out var objFaces);

            List<float> glVertices = new List<float>();
            List<float> glColors = new List<float>();
            List<uint> glIndices = new List<uint>();

            CreateGlArraysFromObjArrays(color, objVertices, objNormals, objFaces, glVertices, glColors, glIndices);

            GlObject glObject = CreateOpenGlObject(Gl, glVertices, glColors, glIndices);
            SetBounds(glObject, objVertices);
            return glObject;
        }

        /// <summary>
        /// I. Fajl belolvasasa
        /// </summary>
        private static unsafe void ReadObjData(string resourceName, out List<float[]> objVertices, out List<float[]> objNormals, out List<ObjFaceVertex[]> objFaces)
        {
            objVertices = new List<float[]>();
            objNormals = new List<float[]>();
            objFaces = new List<ObjFaceVertex[]>();

            var assembly = typeof(ObjResourceReader).Assembly;
            using Stream? objStream = assembly.GetManifestResourceStream(resourceName);
            if (objStream == null)
            {
                string available = string.Join(", ", assembly.GetManifestResourceNames());
                throw new Exception($"Resource '{resourceName}' not found. Available resources: {available}");
            }

            using StreamReader objReader = new StreamReader(objStream);

            string? line;
            while ((line = objReader.ReadLine()) != null)
            {
                string[] parts = line.Split(WhiteSpace, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 0 || parts[0].StartsWith('#')) { continue; }

                switch (parts[0])
                {
                    case "v":
                        objVertices.Add(ParseVector(parts));
                        break;
                    case "vn":
                        objNormals.Add(ParseVector(parts));
                        break;
                    case "f":
                        var face = new ObjFaceVertex[parts.Length - 1];
                        for (int i = 1; i < parts.Length; ++i)
                        {
                            face[i - 1] = ParseFaceVertex(parts[i], objVertices.Count, objNormals.Count);
                        }
                        objFaces.Add(face);
                        break;
                    default:
                        break;
                }
            }
        }

        private static float[] ParseVector(string[] parts)
        {
            /// v x y z [w] vagy vn x y z -> csak az elso 3 szam kell
            return new float[]
            {
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture),
                float.Parse(parts[3], CultureInfo.InvariantCulture)
            };
        }

        private static ObjFaceVertex ParseFaceVertex(string token, int vertexCount, int normalCount)
        {
            string[] indicies = token.Split('/');
            int vertexIndex = ResolveIndex(int.Parse(indicies[0], CultureInfo.InvariantCulture), vertexCount);

            int normalIndex = 0;
            if (indicies.Length >= 3 && indicies[2].Length > 0)
            {
                normalIndex = ResolveIndex(int.Parse(indicies[2], CultureInfo.InvariantCulture), normalCount);
            }
            return new ObjFaceVertex(vertexIndex, normalIndex);
        }

        private static int ResolveIndex(int index, int countSoFar)
        {
            return index > 0 ? index : countSoFar + index + 1;
        }

        /// <summary>
        /// II. OpenGL tombok letrehozasa
        /// </summary>

        private static unsafe void CreateGlArraysFromObjArrays(float[] color, List<float[]> objVertices, List<float[]> objNormals,
            List<ObjFaceVertex[]> objFaces, List<float> glVertices, List<float> glColors, List<uint> glIndices)
        {
            Dictionary<string, int> glVertexIndices = new Dictionary<string, int>();
            

            foreach (var objFace in objFaces)
            {
                for (int i = 1; i + 1 < objFace.Length; i++)
                {
                    ObjFaceVertex[] triangle = [objFace[0], objFace[i], objFace[i + 1]];
                    Vector3D<float> faceNormal = ComputeFaceNormal(objVertices, triangle);

                    foreach (var faceVertex in triangle)
                    {
                        float[] objVertex = objVertices[faceVertex.VertexIndex - 1];

                        Vector3D<float> normal = faceVertex.NormalIndex > 0
                             ? Vector3D.Normalize(ToVector(objNormals[faceVertex.NormalIndex - 1])) // vn a fajlbol (nem biztos, hogy egysegnyi)
                             : faceNormal;

                        float[] glVertex = [objVertex[0], objVertex[1], objVertex[2], normal.X, normal.Y, normal.Z];
                    
                        string key = string.Join(" ", glVertex);
                        if (!glVertexIndices.TryGetValue(key, out int glIndex))
                        { 
                            glIndex = glVertexIndices.Count;
                            glVertexIndices.Add(key, glIndex);

                            glVertices.AddRange(glVertex);
                            glColors.AddRange(color);
                        }
                        glIndices.Add((uint)glIndex);
                    }

                }
            }
        }

        private static Vector3D<float> ComputeFaceNormal(List<float[]> objVertices, ObjFaceVertex[] triangle)
        {
            var a = ToVector(objVertices[triangle[0].VertexIndex - 1]);
            var b = ToVector(objVertices[triangle[1].VertexIndex - 1]);
            var c = ToVector(objVertices[triangle[2].VertexIndex - 1]);

            var cross = Vector3D.Cross(b - a, c - a);

            if (cross.Length < 1e-12f)
            {
                return new Vector3D<float>(0f,1f, 0f); 
            }

            return Vector3D.Normalize(cross);
        }

        private static Vector3D<float> ToVector(float[] v)
        {
            return new Vector3D<float>(v[0], v[1], v[2]);
        }

        private static void SetBounds(GlObject glObject, List<float[]> objVertices)
        {
            var min = new Vector3D<float>(float.MaxValue);
            var max = new Vector3D<float>(float.MinValue);

            foreach (var v in objVertices)
            {
                var p = ToVector(v);
                min = Vector3D.Min(min, p);
                max = Vector3D.Max(max, p);
            }

            glObject.BoundsMin = min;
            glObject.BoundsMax = max;
        }

        /// <summary>
        /// III. Feltoltes GPU-ra
        /// </summary>

        private static unsafe GlObject CreateOpenGlObject(GL Gl, List<float> glVertices, List<float> glColors, List<uint> glIndices)
        {
            uint vao = Gl.GenVertexArray();
            Gl.BindVertexArray(vao);

            uint offsetPos = 0;
            uint offsetNormal = offsetPos + (3 * sizeof(float));
            uint vertexSize = offsetNormal + (3 * sizeof(float));

            uint vertices = Gl.GenBuffer();
            Gl.BindBuffer(GLEnum.ArrayBuffer, vertices);
            Gl.BufferData(GLEnum.ArrayBuffer, (ReadOnlySpan<float>)glVertices.ToArray().AsSpan(), GLEnum.StaticDraw);
            Gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, vertexSize, (void*)offsetPos);
            Gl.EnableVertexAttribArray(0);

            Gl.EnableVertexAttribArray(2);
            Gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, vertexSize, (void*)offsetNormal);

            uint colors = Gl.GenBuffer();
            Gl.BindBuffer(GLEnum.ArrayBuffer, colors);
            Gl.BufferData(GLEnum.ArrayBuffer, (ReadOnlySpan<float>)glColors.ToArray().AsSpan(), GLEnum.StaticDraw);
            Gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, 0, null);
            Gl.EnableVertexAttribArray(1);

            uint indices = Gl.GenBuffer();
            Gl.BindBuffer(GLEnum.ElementArrayBuffer, indices);
            Gl.BufferData(GLEnum.ElementArrayBuffer, (ReadOnlySpan<uint>)glIndices.ToArray().AsSpan(), GLEnum.StaticDraw);

            // eloszor a VAO-t engedjuk el, igy az index buffer kotese benne marad
            Gl.BindVertexArray(0);
            Gl.BindBuffer(GLEnum.ArrayBuffer, 0);

            return new GlObject(vao, vertices, colors, indices, (uint)glIndices.Count, Gl);
        }
    }
}
