using Ambermoon.Data.Enumerations;
using Ambermoon.Render;
using Ambermoon.UI;

namespace Ambermoon;

partial class GameCore
{
    // stored in the configuration, so the immersive mode is kept after a restart
    bool immersiveMode
    {
        get => CoreConfiguration.ImmersiveMode;
        set => CoreConfiguration.ImmersiveMode = value;
    }

    /// <summary>
    /// True if the immersive mode is active and a map is shown.
    /// The mobile touchpad uses a compact layout then.
    /// </summary>
    public bool ImmersiveActive => layout?.ImmersiveActive == true;

    /// <summary>
    /// The immersive mode can be toggled on maps with the key I or the icon at the upper right.
    /// The map then covers the whole screen and only the names of the party members stay.
    /// </summary>
    public void ToggleImmersiveMode()
    {
        if (!Ingame || WindowActive || layout.PopupActive || layout.OptionMenuOpen || !InputEnable ||
            allInputDisabled || BattleActive || layout.IsDragging || CursorType > Data.CursorType.Wait ||
            (layout.Type != LayoutType.Map2D && layout.Type != LayoutType.Map3D))
            return;

        immersiveMode = !immersiveMode;
        layout.SetImmersive(immersiveMode);
        ApplyImmersiveMode();
    }

    /// <summary>
    /// The realistic lighting can be toggled on maps with the key L or the torch icon at the upper right.
    /// </summary>
    public void ToggleRealisticLighting()
    {
        if (!Ingame || WindowActive || layout.PopupActive || layout.OptionMenuOpen || !InputEnable ||
            allInputDisabled || BattleActive || layout.IsDragging || CursorType > Data.CursorType.Wait ||
            (layout.Type != LayoutType.Map2D && layout.Type != LayoutType.Map3D))
            return;

        CoreConfiguration.RealisticLighting = !CoreConfiguration.RealisticLighting;
        RealisticLightingChanged();
    }

    /// <summary>
    /// In the immersive mode the portraits can be expanded or collapsed with the key P
    /// or the small arrow below the immersive icon.
    /// </summary>
    public void ToggleImmersivePortraits()
    {
        if (!layout.ImmersiveActive || WindowActive || layout.PopupActive || layout.OptionMenuOpen || !InputEnable ||
            allInputDisabled || BattleActive || layout.IsDragging)
            return;

        layout.ToggleImmersivePortraits();
    }

    /// <summary>
    /// True if a position is on a visible UI element of the immersive mode (not on the map).
    /// </summary>
    bool IsOnImmersiveUI(Position position)
    {
        if (layout.ImmersiveUIContains(position))
            return true;

        return layout.ImmersiveActive && QuestLogIconVisible && QuestLogIconArea.Contains(position);
    }

    /// <summary>
    /// Applies the immersive mode to the map view. This is called when the
    /// mode is toggled and whenever the map view is (re)created.
    /// </summary>
    void ApplyImmersiveMode()
    {
        if (!Ingame || Map == null)
            return;

        layout.SetImmersive(immersiveMode, false);

        bool active = layout.ImmersiveActive;

        if (mapViewRightFillArea != null)
            mapViewRightFillArea.Visible = !active;

        if (currentWindow.Window == Window.MapView)
            ShowWindowTitle(!active);

        if (is3D)
        {
            bool changed = Global.Map3DViewWidth != (active ? Global.VirtualScreenWidth : Global.DefaultMap3DViewWidth);
            Global.SetMap3DView(active);
            mapViewArea = Map3DViewArea;

            if (changed && renderMap3D != null)
            {
                renderMap3D.RefreshView();
                renderMap3D.UpdateCameraHeight();
                UpdateLight(); // recreates the sky
            }
        }
        else
        {
            ApplyMap2DView();
        }
    }

    /// <summary>
    /// The 2D map view starts below the portraits if they are expanded in the immersive
    /// mode. This is called when they are fully expanded or start to collapse.
    /// </summary>
    internal void ImmersivePortraitsChanged()
    {
        // if a window is open, the view is updated when the map is shown again
        if (Ingame && Map != null && !is3D && layout.ImmersiveActive)
            ApplyMap2DView();
    }

    void ApplyMap2DView()
    {
        Global.SetMap2DView(layout.ImmersiveActive, layout.ImmersivePortraitsShown, Map);
        mapViewArea = Map2DViewArea;

        if (renderMap2D != null && player != null)
        {
            CenterPlayerOnWorldMap();
            renderMap2D.RefreshView(player.Position);
        }

        player2D?.RefreshView();
        var renderArea = Global.Map2DRenderArea;
        ouchSprite.ClipArea = renderArea;

        if (fow2D != null)
        {
            fow2D.Resize(renderArea.Width, renderArea.Height);
            fow2D.X = renderArea.X;
            fow2D.Y = renderArea.Y;

            if (player2D != null)
                fow2D.Center = player2D.DisplayArea.Center;
        }
    }

    /// <summary>
    /// The player must always be in the center of the view on world maps. If the view size changes,
    /// another world map might become the upper left one. The player stays on the same tile.
    /// </summary>
    void CenterPlayerOnWorldMap()
    {
        var map = renderMap2D!.Map;

        if (map?.IsWorldMap != true || player2D == null)
            return;

        int scrollX = player!.Position.X - RenderMap2D.NUM_VISIBLE_TILES_X / 2;
        int scrollY = player.Position.Y - RenderMap2D.NUM_VISIBLE_TILES_Y / 2;
        var newMap = map;

        if (scrollX < 0)
            newMap = MapManager.GetMap(newMap.LeftMapIndex!.Value);
        else if (scrollX >= map.Width)
            newMap = MapManager.GetMap(newMap.RightMapIndex!.Value);

        if (scrollY < 0)
            newMap = MapManager.GetMap(newMap.UpMapIndex!.Value);
        else if (scrollY >= map.Height)
            newMap = MapManager.GetMap(newMap.DownMapIndex!.Value);

        if (newMap == map)
            return;

        int offsetX = scrollX < 0 ? map.Width : scrollX >= map.Width ? -map.Width : 0;
        int offsetY = scrollY < 0 ? map.Height : scrollY >= map.Height ? -map.Height : 0;

        renderMap2D.SetMap(newMap, (uint)(scrollX + offsetX), (uint)(scrollY + offsetY));
        player.Position.X += offsetX;
        player.Position.Y += offsetY;
        player2D.MoveTo(newMap, (uint)player.Position.X, (uint)player.Position.Y, CurrentTicks, true, player.Direction);
    }
}
