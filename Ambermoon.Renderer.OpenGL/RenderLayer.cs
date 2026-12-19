/*
 * RenderLayer.cs - Render layer implementation
 *
 * Copyright (C) 2020-2021  Robert Schneckenhaus <robert.schneckenhaus@web.de>
 *
 * This file is part of Ambermoon.net.
 *
 * Ambermoon.net is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * Ambermoon.net is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with Ambermoon.net. If not, see <http://www.gnu.org/licenses/>.
 */

#if GLES
using Silk.NET.OpenGLES;
#else
using Silk.NET.OpenGL;
#endif
using System;
using System.Collections.Generic;

namespace Ambermoon.Renderer.OpenGL;

using Render;

public class RenderLayer : IRenderLayer, IDisposable
{
    internal static Dictionary<Layer, LayerConfig> DefaultLayerConfigs = new()
    {
        { Layer.Map3DBackground, new ()
        {
            BaseZ = 0.00f,
            EnableBlending = false,
            SupportAnimations = false,
            SupportColoredRects = true,
            Opaque = true
        } },
        { Layer.Map3DBackgroundFog, new ()
        {
            BaseZ = 0.00f,
            EnableBlending = true,
            SupportAnimations = false,
            SupportColoredRects = true,
            Opaque = false
        } },
        { Layer.Map3DCeiling, new ()
        {
            Layered = false,
            BaseZ = 0.00f,
            EnableBlending = false
        } },
        { Layer.Map3D, new ()
        {
            Layered = false,
            BaseZ = 0.00f,
            EnableBlending = false
        } },
        { Layer.Billboards3D, new ()
        {
            Layered = false,
            BaseZ = 0.00f,
            EnableBlending = false
        } },
        { Layer.MapBackground1, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground2, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground3, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground4, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground5, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground6, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground7, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground8, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground9, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.MapBackground10, new ()
        {
            Layered = false,
            BaseZ = 0.01f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.Characters, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground1, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground2, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground3, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground4, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground5, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground6, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground7, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground8, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground9, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.MapForeground10, new ()
        {
            Layered = false,
            BaseZ = 0.31f,
            EnableBlending = false
        } },
        { Layer.FOW, new ()
        {
            // Note: this uses neither colored rects
            // nor textured sprites. Have a look at IFow.
            BaseZ = 0.31f,
            EnableBlending = true,
            SupportAnimations = false,
            SupportTextures = false
        } },
        { Layer.CombatBackground, new ()
        {
            BaseZ = 0.61f,
            EnableBlending = false,
            SupportAnimations = false,
            Opaque = true
        } },
        { Layer.BattleMonsterRow, new ()
        {
            BaseZ = 0.62f,
            EnableBlending = false
        } },
        { Layer.BattleEffects, new ()
        {
            BaseZ = 0.62f,
            EnableBlending = false
        } },
        { Layer.UI, new ()
        {
            BaseZ = 0.70f,
            // blending is used for translucent colored rects (e.g. the bar of the immersive mode)
            EnableBlending = true,
            SupportColoredRects = true
        } },
        { Layer.Items, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = false
        } },
        { Layer.Text, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = false
        } },
        { Layer.SubPixelText, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = false
        } },
        { Layer.SmallDigits, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = false
        } },
        { Layer.MobileOverlays, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            SupportColoredRects = true
        } },
        { Layer.MainMenuGraphics, new ()
        {
            BaseZ = 0.70f,
            SupportPaletteFading = true
        } },
        { Layer.MainMenuText, new ()
        {
            BaseZ = 0.70f
        } },
        { Layer.MainMenuEffects, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            SupportColoredRects = true
        } },
        { Layer.IntroGraphics, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            SupportColoredRects = true,
            Use320x256 = true
        } },
        { Layer.IntroText, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            Use320x256 = true
        } },
        { Layer.IntroEffects, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            SupportColoredRects = true,
            SupportTextures = false,
            Use320x256 = true
        } },
        { Layer.OutroGraphics, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = false,
            Opaque = true
        } },
        { Layer.OutroText, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true
        } },
        { Layer.FantasyIntroGraphics, new ()
        {
            BaseZ = 0.70f,
            Use320x256 = true
        } },
        { Layer.FantasyIntroEffects, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            SupportColoredRects = true,
            SupportTextures = false,
            Use320x256 = true
        } },
        { Layer.Misc, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            SupportColoredRects = true
        } },
        { Layer.Images, new ()
        {
            BaseZ = 0.70f,
            EnableBlending = true,
            RenderToVirtualScreen = false
        } },
        { Layer.Effects, new ()
        {
            BaseZ = 0.97f,
            EnableBlending = true,
            SupportColoredRects = true,
            SupportTextures = false
        } },
        { Layer.Cursor, new ()
        {
            BaseZ = 0.98f,
            EnableBlending = false
        } },
        { Layer.DrugEffect, new ()
        {
            BaseZ = 0.99f,
            EnableBlending = true,
            SupportColoredRects = true,
            SupportTextures = false
        } }
    };

    public Layer Layer { get; } = Layer.None;

    public bool Visible
    {
        get;
        set;
    }

    public PositionTransformation PositionTransformation
    {
        get;
        set;
    } = null;

    public SizeTransformation SizeTransformation
    {
        get;
        set;
    } = null;

    public Render.Texture Texture
    {
        get;
        set;
    } = null;

    public LayerConfig Config { get; private set; }
    public uint TextureFactor => Config.TextureFactor;

    internal RenderBuffer RenderBuffer { get; } = null;

    readonly State state = null;
    readonly RenderBuffer renderBufferColorRects = null;
    RenderBuffer renderBufferSemiTransparent = null;
    readonly Func<RenderBuffer> renderBufferSemiTransparentFactory = null;
    readonly Texture palette = null;
    bool disposed = false;

    public RenderLayer(State state, Layer layer, Texture texture, Texture palette)
    {
        if (layer == Layer.None)
            throw new AmbermoonException(ExceptionScope.Application, "Layer.None should never be used.");

        this.state = state;
        Config = DefaultLayerConfigs[layer];
        bool supportAnimations = Config.SupportAnimations;
        bool layered = Config.Layered;
        bool opaque = Config.Opaque;

        RenderBuffer = new RenderBuffer(state,
            is3D: layer == Layer.Map3DCeiling || layer == Layer.Map3D || layer == Layer.Billboards3D,
            supportAnimations, layered,
            noTexture: !Config.SupportTextures,
            isBillboard: layer == Layer.Billboards3D,
            isText: layer == Layer.Text || layer == Layer.SmallDigits || layer == Layer.SubPixelText,
            opaque,
            fow: layer == Layer.FOW,
            sky: layer == Layer.Map3DBackground,
            texturesWithAlpha: layer == Layer.Misc || layer == Layer.OutroText || layer == Layer.IntroText || layer == Layer.IntroGraphics,
            imageWithoutPalette: layer == Layer.Images || layer == Layer.MobileOverlays,
            Config.TextureFactor,
            fading: Config.SupportPaletteFading,
            subPixel: layer == Layer.SubPixelText);

        renderBufferSemiTransparentFactory = () =>
            new RenderBuffer(state, false, supportAnimations, layered, false, false, false, opaque, layer == Layer.FOW,
                layer == Layer.Map3DBackground, layer == Layer.Misc || layer == Layer.OutroText || layer == Layer.IntroText || layer == Layer.IntroGraphics,
                layer == Layer.Images || layer == Layer.MobileOverlays, Config.TextureFactor, Config.SupportPaletteFading, layer == Layer.SubPixelText);

        if (Config.SupportColoredRects)
            renderBufferColorRects = new RenderBuffer(state, false, false, true, true);

        Layer = layer;
        Texture = texture;
        this.palette = palette;
    }

    public void UsePalette(bool use)
    {
        if (Config.UsePalette == use || !Config.SupportTextures || Layer == Layer.Images || Layer == Layer.MobileOverlays)
            return;

        Config = Config with { UsePalette = use };
    }

    public void SetTextureFactor(uint factor)
    {
        if (Config.TextureFactor == factor || !Config.SupportTextures || Layer == Layer.Images || Layer == Layer.MobileOverlays)
            return;

        Config = Config with { TextureFactor = factor };
        RenderBuffer.SetTextureFactor(factor);
    }

    public void Render()
    {
        if (!Visible)
            return;

        if (Layer == Layer.FOW)
        {
            var fowShader = RenderBuffer.FowShader;

            fowShader.UpdateMatrices(state);
            fowShader.SetZ(Config.BaseZ);
        }
        else
        {
            if (renderBufferColorRects != null)
            {
                EnsureCorrectRenderOrder(renderBufferColorRects);

                var colorShader = renderBufferColorRects.ColorShader;

                colorShader.UpdateMatrices(state);
                colorShader.SetZ(Config.BaseZ);

                renderBufferColorRects.Render();
            }

            if (Texture != null)
            {
                if (Texture is not Texture texture)
                    throw new AmbermoonException(ExceptionScope.Render, "Invalid texture for this renderer.");

                if (Layer == Layer.Map3D || Layer == Layer.Map3DCeiling)
                {
                    Texture3DShader shader = RenderBuffer.Texture3DShader;

                    shader.UsePalette(Config.UsePalette);
                    shader.SetPaletteCount(palette.Height);
                    shader.UpdateMatrices(state);
                    shader.SetDepthScale(state.DepthScale3D);

                    shader.SetSampler(0); // we use texture unit 0 -> see Gl.ActiveTexture below
                    state.Gl.ActiveTexture(GLEnum.Texture0);
                    texture.Bind();

                    if (palette != null)
                    {
                        shader.SetPalette(1);
                        state.Gl.ActiveTexture(GLEnum.Texture1);
                        palette.Bind();
                    }

                    shader.SetAtlasSize((uint)Texture.Width, (uint)Texture.Height);
                    BindRealisticLightmap();
                }
                else if (Layer == Layer.Billboards3D)
                {
                    Billboard3DShader shader = RenderBuffer.Billboard3DShader;

                    shader.UsePalette(Config.UsePalette);
                    shader.SetPaletteCount(palette.Height);
                    shader.UpdateMatrices(state);
                    shader.SetDepthScale(state.DepthScale3D);

                    shader.SetSampler(0); // we use texture unit 0 -> see Gl.ActiveTexture below
                    state.Gl.ActiveTexture(GLEnum.Texture0);
                    texture.Bind();

                    if (palette != null)
                    {
                        shader.SetPalette(1);
                        state.Gl.ActiveTexture(GLEnum.Texture1);
                        palette.Bind();
                    }

                    shader.SetAtlasSize((uint)Texture.Width, (uint)Texture.Height);
                    BindRealisticLightmap();
                }
                else if (Layer == Layer.Text || Layer == Layer.SmallDigits)
                {
                    TextShader shader = RenderBuffer.TextShader;

                    shader.UsePalette(Config.UsePalette);
                    shader.SetPaletteCount(palette.Height);
                    shader.UpdateMatrices(state);

                    shader.SetSampler(0); // we use texture unit 0 -> see Gl.ActiveTexture below
                    state.Gl.ActiveTexture(GLEnum.Texture0);
                    texture.Bind();

                    if (palette != null)
                    {
                        shader.SetPalette(1);
                        state.Gl.ActiveTexture(GLEnum.Texture1);
                        palette.Bind();
                    }

                    shader.SetAtlasSize((uint)Texture.Width, (uint)Texture.Height);
                    shader.SetZ(Config.BaseZ);
                }
                else if (Layer == Layer.SubPixelText)
                {
                    SubPixelTextShader shader = RenderBuffer.SubPixelTextShader;

                    shader.UsePalette(Config.UsePalette);
                    shader.SetPaletteCount(palette.Height);
                    shader.UpdateMatrices(state);

                    shader.SetSampler(0); // we use texture unit 0 -> see Gl.ActiveTexture below
                    state.Gl.ActiveTexture(GLEnum.Texture0);
                    texture.Bind();

                    if (palette != null)
                    {
                        shader.SetPalette(1);
                        state.Gl.ActiveTexture(GLEnum.Texture1);
                        palette.Bind();
                    }

                    shader.SetAtlasSize((uint)Texture.Width, (uint)Texture.Height);
                    shader.SetZ(Config.BaseZ);
                }
                else if (Layer == Layer.Images || Layer == Layer.MobileOverlays)
                {
                    ImageShader shader = RenderBuffer.ImageShader;

                    shader.UpdateMatrices(state);

                    shader.SetSampler(0); // we use texture unit 0 -> see Gl.ActiveTexture below
                    state.Gl.ActiveTexture(GLEnum.Texture0);
                    texture.Bind();

                    shader.SetAtlasSize((uint)Texture.Width, (uint)Texture.Height);
                    shader.SetZ(Config.BaseZ);
                }
                else
                {
                    bool special = Layer == Layer.Misc || Layer == Layer.OutroText || Layer == Layer.IntroText || Layer == Layer.IntroGraphics;
                    bool sky = Layer == Layer.Map3DBackground;
                    TextureShader shader =
                            Config.SupportPaletteFading
                                ? RenderBuffer.FadingTextureShader
                                : special
                                    ? RenderBuffer.AlphaTextureShader
                                    : sky
                                        ? RenderBuffer.SkyShader
                                        : RenderBuffer.Opaque
                                            ? RenderBuffer.OpaqueTextureShader
                                            : RenderBuffer.TextureShader;

                    shader.UsePalette(Config.UsePalette);
                    shader.SetPaletteCount(palette.Height);
                    shader.UpdateMatrices(state);

                    shader.SetSampler(0); // we use texture unit 0 -> see Gl.ActiveTexture below
                    state.Gl.ActiveTexture(GLEnum.Texture0);
                    texture.Bind();

                    if (palette != null)
                    {
                        shader.SetPalette(1);
                        state.Gl.ActiveTexture(GLEnum.Texture1);
                        palette.Bind();
                    }

                    shader.SetAtlasSize((uint)Texture.Width, (uint)Texture.Height);
                    shader.SetZ(Config.BaseZ);
                }
            }
        }

        RenderBuffer?.Render();

        if (renderBufferSemiTransparent != null)
        {
            EnsureCorrectRenderOrder(renderBufferSemiTransparent);

            state.Gl.DepthMask(false);
            renderBufferSemiTransparent.Render();
            state.Gl.DepthMask(true);
        }
    }

    public int GetDrawIndex(ISprite sprite, byte? textColorIndex = null)
    {
        return RenderBuffer.GetDrawIndex(sprite, PositionTransformation,
            SizeTransformation, textColorIndex);
    }

    public int GetDrawIndexWithAlpha(IAlphaSprite sprite)
    {
        renderBufferSemiTransparent ??= renderBufferSemiTransparentFactory();

        return renderBufferSemiTransparent.GetDrawIndex(sprite, PositionTransformation,
            SizeTransformation);
    }

    public int GetDrawIndex(ISurface3D surface)
    {
        return RenderBuffer.GetDrawIndex(surface);
    }

    public int GetDrawIndex(IFow fow)
    {
        return RenderBuffer.GetDrawIndex(fow, PositionTransformation,
            SizeTransformation);
    }

    public void FreeDrawIndex(int index)
    {
        RenderBuffer.FreeDrawIndex(index);
    }

    public void FreeDrawIndexWithAlpha(int index)
    {
        renderBufferSemiTransparent?.FreeDrawIndex(index);
    }

    public void UpdatePosition(int index, ISprite sprite)
    {
        RenderBuffer.UpdatePosition(index, sprite, sprite.BaseLineOffset, PositionTransformation, SizeTransformation);
    }

    public void UpdatePositionWithAlpha(int index, ISprite sprite)
    {
        renderBufferSemiTransparent.UpdatePosition(index, sprite, sprite.BaseLineOffset, PositionTransformation, SizeTransformation);
    }

    public void UpdateTextureAtlasOffset(int index, ISprite sprite)
    {
        RenderBuffer.UpdateTextureAtlasOffset(index, sprite);
    }

    public void UpdateTextureAtlasOffsetWithAlpha(int index, ISprite sprite)
    {
        renderBufferSemiTransparent.UpdateTextureAtlasOffset(index, sprite);
    }

    public void UpdateMaskColor(int index, byte? maskColor)
    {
        RenderBuffer.UpdateMaskColor(index, maskColor);
    }

    public void UpdateMaskColorWithAlpha(int index, byte? maskColor)
    {
        renderBufferSemiTransparent.UpdateMaskColor(index, maskColor);
    }

    public void UpdatePosition(int index, ISurface3D surface)
    {
        RenderBuffer.UpdatePosition(index, surface);
    }

    public void UpdateTextureAtlasOffset(int index, ISurface3D surface)
    {
        RenderBuffer.UpdateTextureAtlasOffset(index, surface);
    }

    public void UpdatePosition(int index, IFow fow)
    {
        RenderBuffer.UpdatePosition(index, fow, fow.BaseLineOffset, PositionTransformation, SizeTransformation);
    }

    public void UpdateDisplayLayer(int index, byte displayLayer)
    {
        RenderBuffer.UpdateDisplayLayer(index, displayLayer);
    }

    public void UpdateAlpha(int index, byte alpha)
    {
        var renderBuffer = RenderBuffer;
        
        if (alpha > 0 && alpha < 255)
            renderBuffer = renderBufferSemiTransparent;

        renderBuffer.UpdateAlpha(index, alpha);
    }

    public void UpdateExtrude(int index, float extrude)
    {
        RenderBuffer.UpdateExtrude(index, extrude);
    }

    /// <summary>
    /// Binds the lightmap of the realistic lighting to its texture unit (if there is one).
    /// </summary>
    void BindRealisticLightmap()
    {
        var lightmap = Texture3DShader.Lightmap;

        if (lightmap == null)
            return;

        state.Gl.ActiveTexture(GLEnum.Texture0 + Texture3DShader.LightmapTextureUnit);
        state.Gl.BindTexture(GLEnum.Texture2D, lightmap.Index);
        state.Gl.ActiveTexture(GLEnum.Texture0);
    }

    public void UpdateBillboardOrientation(int index, Render.ISurface3D surface)
    {
        RenderBuffer.UpdateBillboardOrientation(index, surface);
    }

    public void UpdatePaletteIndex(int index, byte paletteIndex)
    {
        RenderBuffer.UpdatePaletteIndex(index, paletteIndex);
    }

    public void UpdatePaletteIndexWithAlpha(int index, byte paletteIndex)
    {
        renderBufferSemiTransparent.UpdatePaletteIndex(index, paletteIndex);
    }

    public void UpdateTextColorIndex(int index, byte textColorIndex)
    {
        RenderBuffer.UpdateTextColorIndex(index, textColorIndex);
    }

    public void UpdateFOWCenter(int index, Position center)
    {
        RenderBuffer.UpdateCenter(index, center, PositionTransformation);
    }

    public void UpdateFOWRadius(int index, byte radius)
    {
        RenderBuffer.UpdateRadius(index, radius);
    }

    public int GetColoredRectDrawIndex(ColoredRect coloredRect)
    {
        return renderBufferColorRects.GetDrawIndex(coloredRect, PositionTransformation, SizeTransformation);
    }

    public void FreeColoredRectDrawIndex(int index)
    {
        renderBufferColorRects.FreeDrawIndex(index);
    }

    public void UpdateColoredRectPosition(int index, ColoredRect coloredRect)
    {
        renderBufferColorRects.UpdatePosition(index, coloredRect, 0, PositionTransformation, SizeTransformation);
    }

    public void UpdateColoredRectColor(int index, Render.Color color)
    {
        renderBufferColorRects.UpdateColor(index, color);
    }

    public void UpdateColoredRectDisplayLayer(int index, byte displayLayer)
    {
        renderBufferColorRects.UpdateDisplayLayer(index, displayLayer);
    }

    private void EnsureCorrectRenderOrder(RenderBuffer renderBuffer)
    {
        if (!Config.EnableBlending)
            return; // No need for it

        renderBuffer.EnsureCorrectRenderOrder();
    }

    public void Dispose()
    {
        if (!disposed)
        {
            RenderBuffer?.Dispose();
            renderBufferColorRects?.Dispose();
            renderBufferSemiTransparent?.Dispose();
            if (Texture is Texture texture)
                texture?.Dispose();
            Visible = false;

            disposed = true;
        }
    }
}

public class RenderLayerFactory : IRenderLayerFactory
{
    public State State { get; }

    public RenderLayerFactory(State state)
    {
        State = state;
    }

    public IRenderLayer Create(Layer layer, Render.Texture texture, Render.Texture palette)
    {
        if (texture != null && texture is not Texture)
            throw new AmbermoonException(ExceptionScope.Render, "The given texture is not valid for this renderer.");
        if (palette != null && palette is not Texture)
            throw new AmbermoonException(ExceptionScope.Render, "The given palette is not valid for this renderer.");

        return layer switch
        {
            Layer.None => throw new AmbermoonException(ExceptionScope.Render, $"Cannot create render layer for layer {EnumHelper.GetName(layer)}"),
            _ => new RenderLayer(State, layer, texture as Texture, palette as Texture),
        };
    }
}
