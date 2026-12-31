// Nightflow - Shader Tests
// Every pixel a shader draws must be a number: the glow spreads a single one
// that is not over half the screen, as a blinding white ball

using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Nightflow.Rendering;

namespace Nightflow.Tests
{
    [TestFixture]
    public class ShaderTests
    {
        private const int Size = 256;
        private const int Quads = 400;

        // Multisampling shades the pixels on the rim of a shape at their middle,
        // which may lie outside it: the texture coordinates there are less than 0
        // or more than 1, and the root of such a value need not exist.
        // These are the shaders that draw on flat quads
        [TestCase("Nightflow/SpeedLines")]
        [TestCase("Nightflow/NeonParticle")]
        [TestCase("Nightflow/SmokeParticle")]
        [TestCase("Nightflow/GroundFog")]
        [TestCase("Nightflow/NeonEmitter")]
        [TestCase("Nightflow/NeonVertexGlow")]
        public void Shader_DrawsANumberInEveryPixelOnTheRim(string name)
        {
            Material material = CreateMaterial(name);
            Mesh quad = CreateQuad();
            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGBFloat) { antiAliasing = 4 };

            try
            {
                DrawThinQuads(target, quad, material);
                Color[] picture = Read(target);
                Assert.Greater(picture.Count(pixel => IsColor(pixel) && pixel.maxColorComponent > 0f), Size, "something was drawn");
                Assert.AreEqual(0, picture.Count(pixel => !IsColor(pixel)), "pixels that are not a number");
            }
            finally
            {
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(quad);
                Object.DestroyImmediate(material);
            }
        }

        // Should such a pixel ever get into the picture again, it must stay as
        // small as it is: the blur may not smear it over its streaks
        [Test]
        public void MotionBlur_KeepsAPixelThatIsNotANumberToItself()
        {
            Material material = CreateMaterial(MotionBlurPass.ShaderName);
            var picture = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
            var target = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBFloat);

            try
            {
                Color[] pixels = Enumerable.Repeat(Color.gray, Size * Size).ToArray();
                pixels[Size * (Size / 4) + Size / 4] = new Color(float.NaN, float.NaN, float.NaN, 1f);
                picture.SetPixels(pixels);
                picture.Apply();

                // Fast through a tunnel: streaks everywhere but in the middle
                material.SetVector("_BlurTravel", new Vector4(0f, 0f, 8f, 0f));
                material.SetVector("_BlurUp", new Vector4(0f, 1f, 0f, 0.25f));
                material.SetVector("_BlurSide", new Vector4(1f, 0f, 0f, 1f));
                material.SetVector("_BlurWalls", new Vector4(0.125f, 0.125f, 0.5f, 1f));
                material.SetVector("_BlurLens", new Vector4(1f, 1f, 1f, 0f));
                material.SetVector("_BlurCar", new Vector4(-10f, -10f, 0f, 0f));
                material.SetVector("_BlurLimits", new Vector4(8f, 0.12f, 0.05f, 1f / Size));
                material.SetTexture("_BlitTexture", picture);
                material.SetVector("_BlitScaleBias", new Vector4(1f, 1f, 0f, 0f));

                using (var commands = new CommandBuffer())
                {
                    commands.SetRenderTarget(target);
                    commands.ClearRenderTarget(true, true, Color.clear);
                    commands.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3);
                    Graphics.ExecuteCommandBuffer(commands);
                }

                Color[] blurred = Read(target);
                Assert.AreEqual(0, blurred.Count(pixel => !IsColor(pixel)), "pixels that are not a number");
                Assert.Greater(blurred.Count(pixel => Mathf.Abs(pixel.g - Color.gray.g) < 0.01f), Size * Size - 10,
                    "the rest of the picture is as it was");
            }
            finally
            {
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(picture);
                Object.DestroyImmediate(material);
            }
        }

        // Nor may the glow take it for the brightest light there is: with URP's
        // own limit (65472) it lights up half the screen
        [Test]
        public void Glow_HasALimit()
        {
            var effects = new GameObject("Effects");
            try
            {
                effects.AddComponent<PostProcessingController>();
                Assert.IsTrue(effects.GetComponent<Volume>().profile.TryGet(out Bloom bloom));
                Assert.IsTrue(bloom.clamp.overrideState);
                Assert.LessOrEqual(bloom.clamp.value, 100f);
            }
            finally
            {
                Object.DestroyImmediate(effects);
            }
        }

        private static Material CreateMaterial(string shaderName)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device: run it without -nographics");
            if (GraphicsSettings.currentRenderPipeline == null)
                Assert.Ignore("Needs URP: without it Unity draws none of these shaders");

            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, shaderName);
            return new Material(shader);
        }

        private static bool IsColor(Color pixel)
        {
            float sum = pixel.r + pixel.g + pixel.b + pixel.a;
            return !float.IsNaN(sum) && !float.IsInfinity(sum);
        }

        private static Color[] Read(RenderTexture target)
        {
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = target;
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = before;

            Color[] pixels = picture.GetPixels();
            Object.DestroyImmediate(picture);
            return pixels;
        }

        /// <summary>Slivers in every direction, so that most of what they cover is rim.</summary>
        private static void DrawThinQuads(RenderTexture target, Mesh quad, Material material)
        {
            var random = new System.Random(1);
            using (var commands = new CommandBuffer())
            {
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(true, true, Color.clear);
                var camera = new Vector3(0f, 0f, 5f);
                commands.SetViewProjectionMatrices(
                    Matrix4x4.Translate(-camera), Matrix4x4.Ortho(-1f, 1f, -1f, 1f, 0.1f, 10f));
                commands.SetGlobalVector("_WorldSpaceCameraPos", camera);   // For CameraRelative.hlsl
                for (int i = 0; i < Quads; i++)
                {
                    var place = new Vector3(Next(random, -0.9f, 0.9f), Next(random, -0.9f, 0.9f), 0f);
                    var size = new Vector3(Next(random, 0.01f, 0.04f), Next(random, 0.02f, 0.3f), 1f);
                    commands.DrawMesh(quad, Matrix4x4.TRS(place, Quaternion.Euler(0f, 0f, Next(random, 0f, 360f)), size), material, 0, 0);
                }

                Graphics.ExecuteCommandBuffer(commands);
            }
        }

        private static float Next(System.Random random, float from, float to) =>
            Mathf.Lerp(from, to, (float)random.NextDouble());

        private static Mesh CreateQuad()
        {
            var corners = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            var vertices = new Vector3[8];
            var uvs = new Vector2[8];
            var normals = new Vector3[8];
            var colors = new Color[8];
            for (int i = 0; i < 8; i++)
            {
                // The same quad once for each side, for shaders that leave out the back
                Vector2 corner = corners[i % 4];
                vertices[i] = corner - new Vector2(0.5f, 0.5f);
                uvs[i] = corner;
                normals[i] = i < 4 ? Vector3.back : Vector3.forward;
                colors[i] = Color.white;
            }

            var mesh = new Mesh { vertices = vertices, uv = uvs, normals = normals, colors = colors };
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 }, 0);
            return mesh;
        }
    }
}
