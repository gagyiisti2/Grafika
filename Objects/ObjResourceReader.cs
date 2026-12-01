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

            var builder = new MeshBuilder(color);

            foreach (var objFace in objFaces)
            {
                for (int i = 1; i + 1 < objFace.Length; i++)
                {
                    ObjFaceVertex a = objFace[0];
                    ObjFaceVertex b = objFace[i];
                    ObjFaceVertex c = objFace[i + 1];

                    builder.AddTriangle(
                    GetPosition(objVertices, a), GetPosition(objVertices, b), GetPosition(objVertices, c),
                    GetNormal(objNormals, a), GetNormal(objNormals, b), GetNormal(objNormals, c));
                }
            }

            return builder.Build(Gl);
        }

        private static Vector3D<float> GetPosition(List<float[]> objVertices, ObjFaceVertex faceVertex)
        {
            return ToVector(objVertices[faceVertex.VertexIndex - 1]);
        }

        private static Vector3D<float> ToVector(float[] v)
        {
            return new Vector3D<float>(v[0], v[1], v[2]);
        }

        private static Vector3D<float>? GetNormal(List<float[]> objNormals, ObjFaceVertex faceVertex)
        {
            if (faceVertex.NormalIndex <= 0)
                return null;

            return Vector3D.Normalize(ToVector(objNormals[faceVertex.NormalIndex - 1]));
        }

        /// <summary>
        /// Fajl belolvasasa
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

    }
}