using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using static Vortice.Direct3D11.D3D11;

namespace Singularity.NativeGpuVideo;

// Exact CPU-side RK2 table from the original WebGL renderer; float storage,
// double integration, and sentinel values are kept unchanged.
internal static class OrbitTable
{
    internal static float[] Generate(int steps, int rows)
    {
        if (steps < 1 || rows < 2)
            throw new ArgumentOutOfRangeException();
        int stride = checked(steps + 1);
        var data = new float[checked(stride * rows)];
        Array.Fill(data, -1);
        double d = 5.9 / steps;
        for (int i = 0; i < rows; i++)
        {
            double impact = Math.Max(.00001, 24.8 * i / (rows - 1)),
                len = Math.Sqrt(64 * 64 + impact * impact);
            double u = 1 / len,
                p = 64 / (impact * len);
            data[i * stride] = (float)u;
            for (int j = 1; j <= steps; j++)
            {
                double mu = u + .5 * d * p,
                    mp = p + .5 * d * (-u + 3 * u * u);
                u += d * mp;
                p += d * (-mu + 3 * mu * mu);
                if (u <= 0 || u > .51)
                    break;
                data[i * stride + j] = (float)u;
                if (u < .015 && p < 0)
                    break;
            }
        }
        return data;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct GravityParams
{
    public float Width,
        Height,
        Top,
        Clock,
        Temperature,
        Brightness,
        Glow,
        Activity;
    public int Steps,
        Palette,
        DiscStyle;
    public float OrbitRows;
}

internal static class GravitySmoke
{
    internal static int Run(string shaderRoot)
    {
        const int n = 1080,
            steps = 144,
            rows = 8192;
        if (Marshal.SizeOf<GravityParams>() != 48)
            throw new InvalidOperationException("Constant buffer packing");
        var table = OrbitTable.Generate(steps, rows);
        Console.WriteLine(
            $"Orbit table {steps + 1} x {rows}; {table.Length * 4 / 1048576d:F2} MiB"
        );
        D3D11CreateDevice(
                IntPtr.Zero,
                DriverType.Hardware,
                DeviceCreationFlags.BgraSupport,
                new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 },
                out ID3D11Device device,
                out FeatureLevel level,
                out ID3D11DeviceContext context
            )
            .CheckError();
        using (device)
        using (context)
        {
            using var vs = device.CreateVertexShader(
                File.ReadAllBytes(Path.Combine(shaderRoot, "Gravity.vs.cso"))
            );
            using var ps = device.CreatePixelShader(
                File.ReadAllBytes(Path.Combine(shaderRoot, "Gravity.ps.cso"))
            );
            using var lookup = device.CreateTexture2D(
                new Texture2DDescription(
                    Format.R32_Float,
                    (uint)(steps + 1),
                    rows,
                    1,
                    1,
                    BindFlags.ShaderResource
                )
            );
            context.UpdateSubresource(table, lookup, 0, (uint)((steps + 1) * 4));
            using var srv = device.CreateShaderResourceView(lookup);
            using var cb = device.CreateBuffer(48, BindFlags.ConstantBuffer);
            using var render = device.CreateTexture2D(
                new Texture2DDescription(Format.R8G8B8A8_UNorm, n, n, 1, 1, BindFlags.RenderTarget)
            );
            using var target = device.CreateRenderTargetView(render);
            using var staging = device.CreateTexture2D(
                new Texture2DDescription(
                    Format.R8G8B8A8_UNorm,
                    n,
                    n,
                    1,
                    1,
                    BindFlags.None,
                    ResourceUsage.Staging,
                    CpuAccessFlags.Read
                )
            );
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            context.VSSetShader(vs);
            context.PSSetShader(ps);
            context.PSSetShaderResource(0, srv);
            context.PSSetConstantBuffer(0, cb);
            context.OMSetRenderTargets(target);
            context.RSSetViewport(new Viewport(0, 0, n, n));
            var q = new GravityParams
            {
                Width = n,
                Height = n,
                Temperature = 5500,
                Brightness = 1,
                Glow = 1,
                Steps = steps,
                OrbitRows = rows,
            };
            var hashes = new HashSet<string>();
            foreach (var mode in new[] { (0f, 0), (1f, 0), (0f, 5), (1f, 5) })
            {
                q.Top = mode.Item1;
                q.Palette = mode.Item2;
                context.UpdateSubresource(in q, cb);
                context.Draw(3, 0);
                // GPU readback is verification-only, never an animation path.
                context.CopyResource(staging, render);
                context
                    .Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped)
                    .CheckError();
                byte[] pixels = new byte[n * n * 4];
                try
                {
                    for (int y = 0; y < n; y++)
                        Marshal.Copy(
                            IntPtr.Add(mapped.DataPointer, (int)(y * mapped.RowPitch)),
                            pixels,
                            y * n * 4,
                            n * 4
                        );
                }
                finally
                {
                    context.Unmap(staging, 0);
                }
                int colored = 0,
                    transparent = 0;
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if (pixels[i] > 12 || pixels[i + 1] > 12 || pixels[i + 2] > 12)
                        colored++;
                    if (pixels[i + 3] == 0)
                        transparent++;
                }
                if (q.Palette == 0)
                {
                    // Compare integrated radiance after alpha compositing, not
                    // per-pixel symmetry. Turbulent eddies need not be mirrored.
                    double left = 0,
                        right = 0;
                    for (int i = 0; i < pixels.Length; i += 4)
                    {
                        double light =
                            (.213 * pixels[i] + .715 * pixels[i + 1] + .072 * pixels[i + 2])
                            * pixels[i + 3];
                        if (i / 4 % n < n / 2)
                            left += light;
                        else
                            right += light;
                    }
                    double ratio = Math.Max(left, right) / Math.Max(1, Math.Min(left, right));
                    Console.WriteLine($"Disc luminosity ratio top={q.Top} ratio={ratio:F3}");
                    if (!double.IsFinite(ratio) || (q.Top == 1 ? ratio > 1.12 : ratio < 1.3))
                        throw new InvalidOperationException(
                            "Incorrect viewing-angle dependence of disc beaming."
                        );
                }
                int center = ((n / 2) * n + n / 2) * 4;
                if (
                    colored < 100
                    || transparent < 100
                    || pixels[center + 3] < 240
                    || pixels[center] > 8
                    || pixels[center + 1] > 8
                    || pixels[center + 2] > 8
                )
                    throw new InvalidOperationException(
                        "Expected bright disc, transparent background and dark opaque core."
                    );
                string hash = Convert.ToHexString(SHA256.HashData(pixels));
                hashes.Add(hash);
                Console.WriteLine(
                    $"GPU shader {level}: top={q.Top} palette={q.Palette} colored_pixels={colored} transparent_pixels={transparent} center_alpha={pixels[center + 3]} sha256={hash}"
                );
            }
            if (hashes.Count != 4)
                throw new InvalidOperationException(
                    "Distinct shader modes did not produce distinct output."
                );
            context.ClearState();
            context.Flush();
        }
        Console.WriteLine(
            "PASS: four hardware-rendered 1080p gravity shader outputs; transparent background, opaque black core, varied palette and view."
        );
        return 0;
    }
}
