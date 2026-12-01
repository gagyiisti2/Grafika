using Silk.NET.Maths;
using Silk.NET.OpenGL;
using System.Globalization;
using System.Xml;

namespace Objects
{
    internal class ColladaResourceReader
    {
        private const string ColladaNamespace = "http://www.collada.org/2005/11/COLLADASchema";

        private static readonly char[] WhiteSpace = [' ', '\t', '\n', '\r'];

        private record Source(float[] Data, int Stride);
        private record Input(string Semantic, string SourceId, int Offset);

        public static GlObject CreateObjectFromResource(GL Gl, string resourceName, float[] color)
        {
            XmlDocument document = LoadDocument(resourceName);
            
            var ns = new XmlNamespaceManager(document.NameTable);
            ns.AddNamespace("c", ColladaNamespace);

            var builder = new MeshBuilder(color);

            Matrix4X4<float> upAxisCorrection = GetUpAxisCorrection(document, ns);

            XmlNode? visualScene = FindVisualScene(document, ns);
            if (visualScene != null)
            {
                // ha van jelenet kell geometriai transzformacio
                foreach (XmlNode node in visualScene.SelectNodes("c:node", ns)!)
                {
                    ProcessNode(node, upAxisCorrection, document, ns, builder);
                }
            }
            else
            {
                // hanem nem kell
                foreach (XmlNode geometry in document.SelectNodes("//c:library_geometries/c:geometry", ns)!)
                {
                    AddGeometry(geometry, upAxisCorrection, ns, builder);
                }
            }

            return builder.Build(Gl);
        }

        /// <summary>
        /// Dokumentum betoltese
        /// </summary>
        private static XmlDocument LoadDocument(string resourceName)
        {
            var assembly = typeof(ColladaResourceReader).Assembly;
            using Stream? stream = assembly.GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                string available = string.Join(", ", assembly.GetManifestResourceNames());
                throw new Exception($"Resource '{resourceName}' not found. Available: {available}");
            }

            var document = new XmlDocument();
            document.Load(stream);
            return document;
        }

        private static Matrix4X4<float> GetUpAxisCorrection(XmlDocument document, XmlNamespaceManager ns)
        {
            string upAxis = document.SelectSingleNode("/c:COLLADA/c:asset/c:up_axis", ns)?.InnerText.Trim() ?? "Y_UP";
            return upAxis switch
            {
                "Z_UP" => Matrix4X4.CreateRotationX(-MathF.PI / 2f),
                "X_UP" => Matrix4X4.CreateRotationZ(MathF.PI / 2f),
                _ => Matrix4X4<float>.Identity
            };
        }

        private static XmlNode? FindVisualScene(XmlDocument document, XmlNamespaceManager ns)
        {
            string? url = GetAttribute(document.SelectSingleNode("//c:scene/c:instance_visual_scene", ns), "url");
            if (url != null)
            {
                XmlNode? scene = document.SelectSingleNode($"//c:library_visual_scenes/c:visual_scene[@id='{url.TrimStart('#')}']", ns);
                if (scene != null)
                    return scene;
            }
            return document.SelectSingleNode("//c:library_visual_scenes/c:visual_scene", ns);
        }

        /// <summary>
        /// Egy csomopont transzformacioja a szulojehez, geometriai peldanyai, rekurzivan a gyerekei
        /// </summary>
        private static void ProcessNode(XmlNode node, Matrix4X4<float> parentTransform, XmlDocument document, XmlNamespaceManager ns, MeshBuilder builder)
        {
            Matrix4X4<float> worldTransform = ReadNodeTransform(node) * parentTransform;

            foreach (XmlNode instance in node.SelectNodes("c:instance_geometry", ns)!)
            {
                string? url = GetAttribute(instance, "url");
                if (url == null)
                    continue;

                XmlNode? geometry = document.SelectSingleNode($"//c:library_geometries/c:geometry[@id='{url.TrimStart('#')}']", ns);
                if (geometry != null)
                {
                    AddGeometry(geometry, worldTransform, ns, builder);
                }
            }

            foreach (XmlNode child in node.SelectNodes("c:node", ns)!)
            {
                ProcessNode(child, worldTransform, document, ns, builder);
            }
        }

        private static Matrix4X4<float> ReadNodeTransform(XmlNode node)
        {
            Matrix4X4<float> result = Matrix4X4<float>.Identity;

            foreach(XmlNode child in node.ChildNodes)
            {
                if (child.NodeType != XmlNodeType.Element)
                    continue;

                Matrix4X4<float>? transform = child.LocalName switch
                {
                    "matrix" => ReadMatrix(child),
                    "translate" => ReadTranslate(child),
                    "rotate" => ReadRotate(child),
                    "scale" => ReadScale(child),
                    _ => null
                };

                if (transform.HasValue)
                {
                    result = transform.Value * result;
                }
            }
            return result;
        }

        private static Matrix4X4<float> ReadMatrix(XmlNode element)
        {
            float[] m = ParseFloats(element.InnerText);

            var columnVectorMatrix = new Matrix4X4<float>(
                m[0], m[1], m[2], m[3],
                m[4], m[5], m[6], m[7],
                m[8], m[9], m[10], m[11],
                m[12], m[13], m[14], m[15]);

            return Matrix4X4.Transpose(columnVectorMatrix);
        }

        private static Matrix4X4<float> ReadTranslate(XmlNode element)
        {
            float[] v = ParseFloats(element.InnerText);
            return Matrix4X4.CreateTranslation(v[0], v[1], v[2]);
        }

        private static Matrix4X4<float> ReadRotate(XmlNode element)
        {
            float[] v = ParseFloats(element.InnerText);
            var axis = Vector3D.Normalize(new Vector3D<float>(v[0], v[1], v[2]));
            float angle = v[3] * MathF.PI / 180f;
            return Matrix4X4.CreateFromAxisAngle(axis, angle);
        }

        private static Matrix4X4<float> ReadScale(XmlNode element)
        {
            float[] v = ParseFloats(element.InnerText);
            return Matrix4X4.CreateScale(new Vector3D<float>(v[0], v[1], v[2]));
        }

        /// <summary>
        /// Geometria
        /// </summary>

        private static void AddGeometry(XmlNode geometry, Matrix4X4<float> transform, XmlNamespaceManager ns, MeshBuilder builder)
        {
            XmlNode? mesh = geometry.SelectSingleNode("c:mesh", ns);
            if (mesh == null)
                return;

            // 1. minden <source>: id -> szamok + stride
            var sources = new Dictionary<string, Source>();
            foreach (XmlNode source in mesh.SelectNodes("c:source", ns)!)
            {
                string? id = GetAttribute(source, "id");
                XmlNode? floatArray = source.SelectSingleNode("c:float_array", ns);
                if (id == null || floatArray == null)
                    continue;

                string? strideText = GetAttribute(source.SelectSingleNode("c:technique_common/c:accessor", ns), "stride");
                int stride = strideText != null ? int.Parse(strideText, CultureInfo.InvariantCulture) : 1;

                sources[id] = new Source(ParseFloats(floatArray.InnerText), stride);
            }

            // 2. <vertices> 
            XmlNode? verticesNode = mesh.SelectSingleNode("c:vertices", ns);
            if(verticesNode == null) return;

            string? positionSourceId = FindInputSource(verticesNode, "POSITION", ns);
            string? vertexNormalSourceId = FindInputSource(verticesNode, "NORMAL", ns);
            if(positionSourceId == null) return;

            Source positions = sources[positionSourceId];
            Source? vertexNormals = vertexNormalSourceId != null ? sources[vertexNormalSourceId] : null;

            // a normalokat transzformaljuk a pozicio matrix inverz-transzponaltjaval
            Matrix4X4.Invert(transform, out Matrix4X4<float> inverse);
            Matrix4X4<float> normalTransform = Matrix4X4.Transpose(inverse);

            var context = new PrimitiveContext(positions, vertexNormals, sources, transform, normalTransform, builder);

            // 3. a feluletek
            foreach (XmlNode primitive in mesh.ChildNodes)
            {
                if (primitive.NodeType != XmlNodeType.Element) continue;

                switch (primitive.LocalName)
                {
                    case "triangles":
                        AddTriangles(primitive, ns, context);
                        break;

                    case "polylist":
                        AddPolylist(primitive, ns, context);
                        break;

                    case "polygons":
                        AddPolygons(primitive, ns, context);
                        break;
                }
            }
        }

        /// <summary>
        /// Amit egy feluletelem feldolgozasahoz tudni kell
        /// </summary>
        private record PrimitiveContext(Source Positions, Source? VertexNormals, Dictionary<string, Source> Sources,
            Matrix4X4<float> Transform, Matrix4X4<float> NormalTransform, MeshBuilder Builder);

        private static string? FindInputSource(XmlNode parent, string semantic, XmlNamespaceManager ns)
        {
            string? source = GetAttribute(parent.SelectSingleNode($"c:input[@semantic='{semantic}']", ns), "source");
            return source?.TrimStart('#');
        }

        private static void AddTriangles(XmlNode primitive, XmlNamespaceManager ns, PrimitiveContext context)
        {
            int[] p = ParseInts(primitive.SelectSingleNode("c:p", ns)?.InnerText);
            List<Input> inputs = ReadInputs(primitive, ns);
            int cornerCount = p.Length / GetCornerStride(inputs);

            // minden lap 3 sarku
            int[] faceSizes = Enumerable.Repeat(3, cornerCount / 3).ToArray();
            AddFaces(p, faceSizes, inputs, context);
        }

        private static void AddPolylist(XmlNode primitive, XmlNamespaceManager ns, PrimitiveContext context)
        {
            int[] p = ParseInts(primitive.SelectSingleNode("c:p", ns)?.InnerText);
            // a vcount mondja meg, melyik lap hany sarku
            int[] faceSizes = ParseInts(primitive.SelectSingleNode("c:vcount", ns)?.InnerText);
            AddFaces(p, faceSizes, ReadInputs(primitive, ns), context);
        }

        private static void AddPolygons(XmlNode primitive, XmlNamespaceManager ns, PrimitiveContext context)
        {
            List<Input> inputs = ReadInputs(primitive, ns);
            int cornerStride = GetCornerStride(inputs);

            // minden <p> egy kulon lap
            foreach (XmlNode pNode in primitive.SelectNodes("c:p", ns)!)
            {
                int[] p = ParseInts(pNode.InnerText);
                AddFaces(p, [p.Length / cornerStride], inputs, context);
            }
        }

        private static void AddFaces(int[] p, int[] faceSizes, List<Input> inputs, PrimitiveContext context)
        {
            int cornerStride = GetCornerStride(inputs);

            Input? vertexInput = inputs.FirstOrDefault(i => i.Semantic == "VERTEX");
            Input? normalInput = inputs.FirstOrDefault(i => i.Semantic == "NORMAL");
            if (vertexInput == null)
                return;

            Source? normalSource = normalInput != null ? context.Sources[normalInput.SourceId] : null;

            int firstCorner = 0;
            foreach (int faceSize in faceSizes)
            {
                for (int k = 1; k + 1 < faceSize; k++)
                {
                    int[] corners = [firstCorner, firstCorner + k, firstCorner + k + 1];

                    var positions = new Vector3D<float>[3];
                    var normals = new Vector3D<float>?[3];

                    for (int j = 0; j < 3; j++)
                    {
                        int cornerStart = corners[j] * cornerStride;
                        int vertexIndex = p[cornerStart + vertexInput.Offset];

                        positions[j] = TransformPosition(ReadVector(context.Positions, vertexIndex), context.Transform);

                        if (normalInput != null && normalSource != null)
                        {
                            normals[j] = TransformNormal(ReadVector(normalSource, p[cornerStart + normalInput.Offset]), context);
                        }
                        else if (context.VertexNormals != null)
                        {
                            normals[j] = TransformNormal(ReadVector(context.VertexNormals, vertexIndex), context);
                        }
                        else
                        {
                            normals[j] = null;
                        }

                    }
                    context.Builder.AddTriangle(positions[0], positions[1], positions[2], normals[0], normals[1], normals[2]);
                }
                firstCorner += faceSize;
            }
        }

        private static Vector3D<float> TransformNormal(Vector3D<float> normal, PrimitiveContext context)
        {
            return Vector3D.Normalize(TransformDirection(normal, context.NormalTransform));
        }

        /// <summary>
        /// Pont transzformalasa sorvektoros konvencioban: [x y z 1] * M
        /// </summary>
        private static Vector3D<float> TransformPosition(Vector3D<float> p, Matrix4X4<float> m)
        {
            return new Vector3D<float>(
                p.X * m.M11 + p.Y * m.M21 + p.Z * m.M31 + m.M41,
                p.X * m.M12 + p.Y * m.M22 + p.Z * m.M32 + m.M42,
                p.X * m.M13 + p.Y * m.M23 + p.Z * m.M33 + m.M43);
        }

        /// <summary>
        /// Irany transzformalasa: [x y z 0] * M
        /// </summary>
        private static Vector3D<float> TransformDirection(Vector3D<float> d, Matrix4X4<float> m)
        {
            return new Vector3D<float>(
                d.X * m.M11 + d.Y * m.M21 + d.Z * m.M31,
                d.X * m.M12 + d.Y * m.M22 + d.Z * m.M32,
                d.X * m.M13 + d.Y * m.M23 + d.Z * m.M33);
        }

        private static List<Input> ReadInputs(XmlNode primitive, XmlNamespaceManager ns)
        {
            var inputs = new List<Input>();
            foreach (XmlNode input in primitive.SelectNodes("c:input", ns)!)
            {
                string? semantic = GetAttribute(input, "semantic");
                string? source = GetAttribute(input, "source");
                string? offset = GetAttribute(input, "offset");
                if (semantic == null || source == null || offset == null)
                    continue;

                inputs.Add(new Input(semantic, source.TrimStart('#'), int.Parse(offset, CultureInfo.InvariantCulture)));
            }
            return inputs;
        }
        private static int GetCornerStride(List<Input> inputs)
        {
            return inputs.Count == 0 ? 1 : inputs.Max(i => i.Offset) + 1;
        }

        /// <summary>
        /// Seged fuggvenyek
        /// </summary>
        private static Vector3D<float> ReadVector(Source source, int index)
        {
            int start = index * source.Stride;
            return new Vector3D<float>(source.Data[start], source.Data[start + 1], source.Data[start + 2]);
        }
        private static float[] ParseFloats(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return [];

            return text.Split(WhiteSpace, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => float.Parse(s, CultureInfo.InvariantCulture))
                .ToArray();
        }

        private static int[] ParseInts(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return [];

            return text.Split(WhiteSpace, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.Parse(s, CultureInfo.InvariantCulture))
                .ToArray();
        }
        private static string? GetAttribute(XmlNode? node, string name)
        {
            return node?.Attributes?[name]?.Value;
        }

    }
}
