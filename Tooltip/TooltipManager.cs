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

    private TooltipData _activeData;
    private TooltipView _activeTooltip;
    private PlacementConfig _config;

    /// <summary>Placement last used for a rect reference; kept while it fits so the tooltip doesn't jump.</summary>
    private Placement? _currentPlacement;

    private KeepOpenArea? _keepOpenArea;
    private float _pointerLeftKeepOpenAreaAt;
    private Dictionary<Type, TooltipView> _prefabMap;
    private RectTransform _reference;
    private Canvas _tooltipCanvas;
    private RectTransform _tooltipContainer;

    private bool IsTrackingMouse => !_reference;

    private void Awake() {
        Instance = this;
        _tooltipContainer = TooltipContainer.GetComponent<RectTransform>();
        _tooltipCanvas = _tooltipContainer.GetComponentInParent<Canvas>().rootCanvas;
        _prefabMap = prefabRegistry.ToDictionary(v => v.DataType, v => v);
    }

    private void LateUpdate() {
        if (!_activeTooltip || !_activeTooltip.isActiveAndEnabled) return;
        UpdatePosition();
        if (_keepOpenArea.HasValue) HideWhenPointerLeftKeepOpenArea(_keepOpenArea.Value);
    }

    /// <summary>Shows a tooltip next to <paramref name="reference"/>, or next to the mouse if it is null.</summary>
    public void ShowTooltip(TooltipData data, PlacementConfig config, RectTransform reference = null) {
        Show(data, config, reference, null);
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
        Show(data, config, reference, new KeepOpenArea(trigger, keepOpenDistance));
    }

    public void HideTooltip() {
        _keepOpenArea = null;
        if (_activeTooltip) _activeTooltip.gameObject.SetActive(false);
    }

    private void Show(TooltipData data, PlacementConfig config, RectTransform reference, KeepOpenArea? keepOpenArea) {
        _config = config;
        _reference = reference;
        _keepOpenArea = keepOpenArea;
        _pointerLeftKeepOpenAreaAt = float.PositiveInfinity;
        // Coming back to the trigger of a tooltip kept open would otherwise rebuild it, e.g. in the middle of a drag
        var isAlreadyShown = _activeTooltip && _activeTooltip.isActiveAndEnabled && data == _activeData;
        if (isAlreadyShown) return;

        _currentPlacement = null;
        _activeData = data;
        var type = data.GetType();
        TooltipView prefab = null;
        while (type != null && !_prefabMap.TryGetValue(type, out prefab))
            type = type.BaseType; // fallback up the hierarchy

        if (_activeTooltip) {
            _activeTooltip.Dispose();
            Destroy(_activeTooltip.gameObject);
            _activeTooltip = null;
        }

        if (!prefab) {
            Debug.LogError($"No tooltip prefab found for type {data.GetType()}");
            return;
        }

        _activeTooltip = Instantiate(prefab, _tooltipContainer);
        var rectTransform = (RectTransform)_activeTooltip.transform;
        rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        _activeTooltip.Bind(data);
        Canvas.ForceUpdateCanvases(); // flush layout so rect sizes are accurate
        UpdatePosition();
    }

    private void HideWhenPointerLeftKeepOpenArea(KeepOpenArea area) {
        if (!area.Trigger || !area.Trigger.gameObject.activeInHierarchy) {
            HideTooltip();
            return;
        }

        if (IsPointerIn(area) || Mouse.current.leftButton.isPressed) {
            _pointerLeftKeepOpenAreaAt = float.PositiveInfinity;
            return;
        }

        _pointerLeftKeepOpenAreaAt = Mathf.Min(_pointerLeftKeepOpenAreaAt, Time.unscaledTime);
        if (Time.unscaledTime - _pointerLeftKeepOpenAreaAt >= keepOpenGraceSeconds) HideTooltip();
    }

    private bool IsPointerIn(KeepOpenArea area) {
        var pointer = _tooltipContainer.ScreenToLocal(Mouse.current.position.ReadValue());
        var trigger = area.Trigger.GetRectIn(_tooltipContainer);
        var tooltip = ((RectTransform)_activeTooltip.transform).GetRectIn(_tooltipContainer);
        return Grow(trigger, area.Distance).Contains(pointer) || Grow(tooltip, area.Distance).Contains(pointer);
    }

    private static Rect Grow(Rect rect, float distance) {
        return Rect.MinMaxRect(rect.xMin - distance, rect.yMin - distance, rect.xMax + distance, rect.yMax + distance);
    }

    private void UpdatePosition() {
        var tooltip = (RectTransform)_activeTooltip.transform;
        if (IsTrackingMouse) {
            // Solved from the preferred placement every frame, so it flips back once there's room again
            tooltip.PlaceNextTo(GetMouseRect(), _tooltipContainer, _config);
            return;
        }

        var reference = _reference.GetRectIn(_tooltipContainer);
        _currentPlacement = tooltip.PlaceNextTo(reference, _tooltipContainer, _config, _currentPlacement).Placement;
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