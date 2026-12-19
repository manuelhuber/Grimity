using System;
using System.Collections.Generic;
using System.Linq;
using Grimity.Data;
using Grimity.Positioning;
using Grimity.RectTransformUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Grimity.Tooltip {
public class TooltipManager : MonoBehaviour {
    public static TooltipManager Instance;

    [SerializeField] private List<TooltipView> prefabRegistry;
    [SerializeField] public GameObject TooltipContainer;

    [Tooltip("Area around the mouse hotspot that tooltips following the mouse keep clear of, e.g. the cursor sprite")]
    [SerializeField]
    private Sides mouseMargins;

    [Tooltip("Canvas the cursor is drawn on; the mouse margins are in its units. Empty if it is the tooltips' canvas")]
    [SerializeField]
    private Canvas cursorCanvas;

    [Tooltip("How long the pointer may be away from a tooltip kept open nearby before it closes")]
    [Min(0)]
    [SerializeField]
    private float keepOpenGraceSeconds = 0.2f;

    private readonly OpenTooltip _nestedTooltip = new();
    private readonly OpenTooltip _tooltip = new();
    private Dictionary<Type, TooltipView> _prefabMap;
    private Canvas _tooltipCanvas;
    private RectTransform _tooltipContainer;

    private void Awake() {
        Instance = this;
        _tooltipContainer = TooltipContainer.GetComponent<RectTransform>();
        _tooltipCanvas = _tooltipContainer.GetComponentInParent<Canvas>().rootCanvas;
        _prefabMap = prefabRegistry.ToDictionary(v => v.DataType, v => v);
    }

    private void LateUpdate() {
        UpdateTooltip(_tooltip);
        UpdateTooltip(_nestedTooltip);
    }

    /// <summary>
    /// Shows a tooltip next to <paramref name="reference"/>, or next to the mouse if it is null. If
    /// <paramref name="trigger"/> is part of an open tooltip, that one stays open below the new one.
    /// </summary>
    public void ShowTooltip(
        TooltipData data,
        PlacementConfig config,
        RectTransform reference,
        RectTransform trigger
    ) {
        Show(data, config, reference, trigger, null);
    }

    /// <summary>
    /// Shows a tooltip next to <paramref name="reference"/> that stays open while the pointer is within
    /// <paramref name="keepOpenDistance"/> of <paramref name="trigger"/> or of the tooltip, so the player can use
    /// what it shows. Its view needs its own Canvas and GraphicRaycaster to receive the pointer.
    /// </summary>
    public void ShowTooltipKeptOpenNearby(
        TooltipData data,
        PlacementConfig config,
        RectTransform reference,
        RectTransform trigger,
        float keepOpenDistance
    ) {
        Show(data, config, reference, trigger, new KeepOpenArea(trigger, keepOpenDistance));
    }

    /// <summary>
    /// Hides the open tooltip, or only the one on top of it if <paramref name="trigger"/> is part of the open one.
    /// </summary>
    public void HideTooltip(RectTransform trigger) {
        Hide(TooltipFor(trigger));
    }

    private OpenTooltip TooltipFor(RectTransform trigger) {
        var isInsideTooltip = _tooltip.View && trigger.IsChildOf(_tooltip.View.transform);
        return isInsideTooltip ? _nestedTooltip : _tooltip;
    }

    private void Hide(OpenTooltip tooltip) {
        if (tooltip == _tooltip) Hide(_nestedTooltip);
        tooltip.KeepOpenArea = null;
        if (tooltip.View) tooltip.View.gameObject.SetActive(false);
    }

    private void Show(
        TooltipData data,
        PlacementConfig config,
        RectTransform reference,
        RectTransform trigger,
        KeepOpenArea? keepOpenArea
    ) {
        var tooltip = TooltipFor(trigger);
        // Coming back to the trigger of a tooltip kept open would otherwise rebuild it, e.g. in the middle of a drag
        var isAlreadyShown = tooltip.IsShown && data == tooltip.Data;
        if (!isAlreadyShown) Hide(tooltip);

        tooltip.Config = config;
        tooltip.Reference = reference;
        tooltip.KeepOpenArea = keepOpenArea;
        tooltip.PointerLeftKeepOpenAreaAt = float.PositiveInfinity;
        if (isAlreadyShown) return;

        tooltip.CurrentPlacement = null;
        tooltip.Data = data;
        var type = data.GetType();
        TooltipView prefab = null;
        while (type != null && !_prefabMap.TryGetValue(type, out prefab))
            type = type.BaseType; // fallback up the hierarchy

        if (tooltip.View) {
            tooltip.View.Dispose();
            Destroy(tooltip.View.gameObject);
            tooltip.View = null;
        }

        if (!prefab) {
            Debug.LogError($"No tooltip prefab found for type {data.GetType()}");
            return;
        }

        tooltip.View = Instantiate(prefab, _tooltipContainer);
        tooltip.Rect.anchorMin = tooltip.Rect.anchorMax = new Vector2(0.5f, 0.5f);
        tooltip.View.Bind(data);
        Canvas.ForceUpdateCanvases(); // flush layout so rect sizes are accurate
        UpdatePosition(tooltip);
    }

    private void UpdateTooltip(OpenTooltip tooltip) {
        if (!tooltip.IsShown) return;
        UpdatePosition(tooltip);
        if (tooltip.KeepOpenArea.HasValue) HideWhenPointerLeftKeepOpenArea(tooltip, tooltip.KeepOpenArea.Value);
    }

    private void HideWhenPointerLeftKeepOpenArea(OpenTooltip tooltip, KeepOpenArea area) {
        if (!area.Trigger || !area.Trigger.gameObject.activeInHierarchy) {
            Hide(tooltip);
            return;
        }

        if (IsPointerIn(tooltip, area) || Mouse.current.leftButton.isPressed) {
            tooltip.PointerLeftKeepOpenAreaAt = float.PositiveInfinity;
            return;
        }

        tooltip.PointerLeftKeepOpenAreaAt = Mathf.Min(tooltip.PointerLeftKeepOpenAreaAt, Time.unscaledTime);
        if (Time.unscaledTime - tooltip.PointerLeftKeepOpenAreaAt >= keepOpenGraceSeconds) Hide(tooltip);
    }

    private bool IsPointerIn(OpenTooltip tooltip, KeepOpenArea area) {
        var pointer = _tooltipContainer.ScreenToLocal(Mouse.current.position.ReadValue());
        var triggerRect = area.Trigger.GetRectIn(_tooltipContainer);
        var tooltipRect = tooltip.Rect.GetRectIn(_tooltipContainer);
        return Grow(triggerRect, area.Distance).Contains(pointer) ||
               Grow(tooltipRect, area.Distance).Contains(pointer);
    }

    private static Rect Grow(Rect rect, float distance) {
        return Rect.MinMaxRect(rect.xMin - distance, rect.yMin - distance, rect.xMax + distance, rect.yMax + distance);
    }

    private void UpdatePosition(OpenTooltip tooltip) {
        if (tooltip.IsTrackingMouse) {
            // Solved from the preferred placement every frame, so it flips back once there's room again
            tooltip.Rect.PlaceNextTo(GetMouseRect(), _tooltipContainer, tooltip.Config);
            return;
        }

        var reference = tooltip.Reference.GetRectIn(_tooltipContainer);
        tooltip.CurrentPlacement = tooltip.Rect
            .PlaceNextTo(reference, _tooltipContainer, tooltip.Config, tooltip.CurrentPlacement)
            .Placement;
    }

    private Rect GetMouseRect() {
        var mouse = _tooltipContainer.ScreenToLocal(Mouse.current.position.ReadValue());
        var tooltipUnitsPerCursorUnit = cursorCanvas ? cursorCanvas.scaleFactor / _tooltipCanvas.scaleFactor : 1;
        return Rect.MinMaxRect(
            mouse.x - mouseMargins.Left * tooltipUnitsPerCursorUnit,
            mouse.y - mouseMargins.Bottom * tooltipUnitsPerCursorUnit,
            mouse.x + mouseMargins.Right * tooltipUnitsPerCursorUnit,
            mouse.y + mouseMargins.Top * tooltipUnitsPerCursorUnit
        );
    }

    private class OpenTooltip {
        public PlacementConfig Config;

        /// <summary>Placement last used for a rect reference; kept while it fits so the tooltip doesn't jump.</summary>
        public Placement? CurrentPlacement;

        public TooltipData Data;
        public KeepOpenArea? KeepOpenArea;
        public float PointerLeftKeepOpenAreaAt;
        public RectTransform Reference;
        public TooltipView View;

        public bool IsShown => View && View.isActiveAndEnabled;
        public bool IsTrackingMouse => !Reference;
        public RectTransform Rect => (RectTransform)View.transform;
    }

    private readonly struct KeepOpenArea {
        public readonly RectTransform Trigger;
        public readonly float Distance;

        public KeepOpenArea(RectTransform trigger, float distance) {
            Trigger = trigger;
            Distance = distance;
        }
    }
}
}