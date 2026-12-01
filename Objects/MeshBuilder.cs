using Silk.NET.Maths;
using Silk.NET.OpenGL;

namespace Objects
{
    /// Formatol fuggetlen: haromszogekbol GPU-ra tolt
    /// Az OBJ es a COLLADA is hasznalja
    internal class MeshBuilder
    {
        private readonly float[] color;
        List<float> glVertices = new List<float>();
        List<float> glColors = new List<float>();
        List<uint> glIndices = new List<uint>();

        // kulcs: x y z nx ny nz -> GL csucsindex
        private readonly Dictionary<string, int> glVertexIndices = new Dictionary<string, int>();

        private Vector3D<float> boundsMin = new Vector3D<float>(float.MaxValue);
        private Vector3D<float> boundsMax = new Vector3D<float>(float.MinValue);

        public MeshBuilder(float[] color)
        {
            this.color = color;
        }

        public void AddTriangle(Vector3D<float> a, Vector3D<float> b, Vector3D<float> c,
            Vector3D<float>? normalA, Vector3D<float>? normalB, Vector3D<float>? normalC)
        {
            Vector3D<float> faceNormal = ComputeFaceNormal(a, b, c);

            AddVertex(a, normalA ?? faceNormal);
            AddVertex(b, normalB ?? faceNormal);
            AddVertex(c, normalC ?? faceNormal);
        }

        private void AddVertex(Vector3D<float> position, Vector3D<float> normal)
        {
            float[] glVertex = [position.X, position.Y, position.Z, normal.X, normal.Y, normal.Z];

            string key = string.Join(" ", glVertex);
            if (!glVertexIndices.TryGetValue(key, out int glIndex))
            {
                glIndex = glVertexIndices.Count;
                glVertexIndices.Add(key, glIndex);

                glVertices.AddRange(glVertex);
                glColors.AddRange(color);

                boundsMin = Vector3D.Min(boundsMin, position);
                boundsMax = Vector3D.Max(boundsMax, position);
            }
            glIndices.Add((uint)glIndex);
        }

        private static Vector3D<float> ComputeFaceNormal(Vector3D<float> a, Vector3D<float> b, Vector3D<float> c)
        {
            var cross = Vector3D.Cross(b - a, c - a);

            if (cross.Length < 1e-12f)
            {
                return new Vector3D<float>(0f, 1f, 0f);
            }

            return Vector3D.Normalize(cross);
        }

        public unsafe GlObject Build(GL Gl)
        {
            if (glIndices.Count == 0)
                throw new Exception("The model does not contain any triangles.");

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

            return new GlObject(vao, vertices, colors, indices, (uint)glIndices.Count, Gl)
            {
                BoundsMin = boundsMin,
                BoundsMax = boundsMax
            };
        }
    }


}
