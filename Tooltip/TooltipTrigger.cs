using Grimity.Positioning;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Grimity.Tooltip {
public class TooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler {
    [SerializeField] private TooltipReference reference = TooltipReference.Mouse;

    [SerializeField, ShowIf(nameof(reference), TooltipReference.Rect)]
    private RectTransform referenceRect;

    [SerializeField, LabelText("$" + nameof(PlacementLabel))]
    private PlacementConfig placement = PlacementConfig.Cursor;

    [Tooltip(
        "Use the first TooltipAnchor in the parents instead of the reference and placement above, if there is one")]
    [SerializeField]
    private bool useParentAnchor;

    [Tooltip(
        "Keep the tooltip open while the pointer is near this trigger or the tooltip, so the player can use what " +
        "it shows. Its view needs its own Canvas and GraphicRaycaster")]
    [InfoBox("A tooltip following the mouse can't be reached", InfoMessageType.Warning, nameof(IsUnreachable))]
    [SerializeField]
    private bool keepOpenNearby;

    [Tooltip("How far the pointer may move away from this trigger and the tooltip before it closes")]
    [ShowIf(nameof(keepOpenNearby))]
    [Min(0)]
    [SerializeField]
    private float keepOpenDistance = 8f;

    private TooltipData _data;
    protected bool _isPointerOver;

    private TooltipManager _tooltipManager;

    protected TooltipManager Manager {
        get {
            if (!_tooltipManager) _tooltipManager = TooltipManager.Instance;
            return _tooltipManager;
        }
    }

    private string PlacementLabel => useParentAnchor ? "Placement (without anchor)" : "Placement";
    private bool IsUnreachable => keepOpenNearby && !useParentAnchor && reference == TooltipReference.Mouse;

    public TooltipReference Reference {
        get => reference;
        set {
            reference = value;
            UpdateTooltip();
        }
    }

    /// <summary>Rect to place the tooltip next to; setting it switches to <see cref="TooltipReference.Rect"/>.</summary>
    public RectTransform ReferenceRect {
        get => referenceRect;
        set {
            referenceRect = value;
            reference = TooltipReference.Rect;
            UpdateTooltip();
        }
    }

    /// <summary>Placement next to the reference; ignored when a parent <see cref="TooltipAnchor"/> is used.</summary>
    public PlacementConfig Placement {
        get => placement;
        set {
            placement = value;
            UpdateTooltip();
        }
    }

    /// <summary>Whether a <see cref="TooltipAnchor"/> in the parents overrides the reference and placement.</summary>
    public bool UseParentAnchor {
        get => useParentAnchor;
        set {
            useParentAnchor = value;
            UpdateTooltip();
        }
    }

    private void OnDisable() {
        if (_isPointerOver) Manager.HideTooltip((RectTransform)transform);
        // Disabled components get no OnPointerExit, so the flag would otherwise outlive the hover
        _isPointerOver = false;
    }

    protected virtual void OnDestroy() {
        _data?.Dispose();
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected() {
        var (config, rect) = ResolvePlacement();
        Positioning.Editor.PlacementGizmos.Draw(rect, config);
    }
#endif

    public void OnPointerEnter(PointerEventData eventData) {
        _isPointerOver = true;
        UpdateTooltip();
    }

    public void OnPointerExit(PointerEventData eventData) {
        // A tooltip kept open nearby is closed by the manager once the pointer is away from it, too
        if (!keepOpenNearby) Manager.HideTooltip((RectTransform)transform);
        _isPointerOver = false;
    }

    public void SetData(TooltipData data) {
        _data?.Dispose();
        _data = data;
        if (_isPointerOver && data == null) Manager.HideTooltip((RectTransform)transform);
        UpdateTooltip();
    }

    protected virtual void UpdateTooltip() {
        if (!_isPointerOver) return;
        if (_data != null) {
            var (config, rect) = ResolvePlacement();
            if (keepOpenNearby) {
                Manager.ShowTooltipKeptOpenNearby(_data, config, rect, (RectTransform)transform, keepOpenDistance);
            } else {
                Manager.ShowTooltip(_data, config, rect, (RectTransform)transform);
            }
        }
    }

    /// <summary>The placement and reference rect to use; a null rect means the mouse.</summary>
    public (PlacementConfig config, RectTransform reference) ResolvePlacement() {
        if (useParentAnchor) {
            var anchor = GetComponentInParent<TooltipAnchor>();
            if (anchor) return (anchor.Placement, anchor.RectTransform);
        }

        return reference switch {
            TooltipReference.Mouse => (placement, null),
            TooltipReference.Rect when referenceRect => (placement, referenceRect),
            _ => (placement, (RectTransform)transform)
        };
    }
}
}