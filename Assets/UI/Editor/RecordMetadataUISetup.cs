using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/**
 * @brief Creates and configures the record metadata UI in the Unity Editor.
 *
 * Run Tools > Zensor > Setup Record Metadata UI with the relevant scene objects loaded.
 * The tool uses RecordInfoCanvas and RecordInfoPanel for the panel, and looks for
 * Info, CloseInfo, BrowseMore and Play directly below VinylSelectCanvas.
 * If VinylSelectCanvas is absent, RecordInfoCanvas is used as the button root.
 * A loaded VinylSelectController is needed to configure VinylSelectionUI.
 *
 * Layout and button style constants in this class are applied when Setup() runs;
 * the canvas scales against a 1920 x 1080 reference resolution. This editor-only
 * tool is not executed in a player build.
 * @see RecordInfoUI
 * @see VinylSelectionUI
 */
public static class RecordMetadataUISetup
{
    private const string CanvasName = "RecordInfoCanvas";
    private const string VinylSelectCanvasName = "VinylSelectCanvas";
    private const string PanelName = "RecordInfoPanel";
    private static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);
    private static readonly Vector2 PanelAnchor = new Vector2(1f, 0.5f);
    private static readonly Vector2 PanelPivot = new Vector2(1f, 0.5f);
    private static readonly Vector2 PanelPosition = new Vector2(-185.03503f, -28.144318f);
    private static readonly Vector2 PanelSize = new Vector2(748.7676f, 1001.6851f);
    private static readonly Vector2 TopRightButtonAnchor = new Vector2(1f, 1f);
    private static readonly Vector2 TopRightButtonPivot = new Vector2(1f, 1f);
    private static readonly Vector2 TopRightPrimaryPosition = new Vector2(-20f, -20f);
    private static readonly Vector2 TopRightSecondaryPosition = new Vector2(-190f, -20f);
    private static readonly Vector2 ButtonSize = new Vector2(160f, 30f);
    private static readonly Color PositiveButtonColor = new Color(0.24705882f, 0.68235296f, 0.3529412f, 1f);
    private static readonly Color PositiveButtonHighlight = new Color(0.3372549f, 0.78431374f, 0.43529412f, 1f);
    private static readonly Color PositiveButtonPressed = new Color(0.18431373f, 0.56078434f, 0.28235295f, 1f);
    private static readonly Color ExitButtonColor = new Color(0.8509804f, 0.34509805f, 0.22745098f, 1f);
    private static readonly Color ExitButtonHighlight = new Color(0.9411765f, 0.44313726f, 0.30980393f, 1f);
    private static readonly Color ExitButtonPressed = new Color(0.68235296f, 0.23137255f, 0.15686275f, 1f);

    /**
     * @brief Creates or reuses the panel, assigns its fields and styles existing buttons.
     *
     * Reapplies configured layout values and removes obsolete PlayableText and CoverImage
     * children. This can overwrite manual layout adjustments. Existing button click
     * callbacks are not configured here and must already be wired in the scene.
     * Configure() is called without guidance references, so reassign optional guidance
     * fields afterwards if needed. The active scene is marked dirty but not saved.
     */
    [MenuItem("Tools/Zensor/Setup Record Metadata UI")]
    public static void Setup()
    {
        // Create or reuse the main UI containers before adding the individual UI fields.
        var canvas = GetOrCreateCanvas();
        var panel = GetOrCreatePanel(canvas.transform);
        var vinylButtonCanvas = FindSceneObjectTransform(VinylSelectCanvasName);
        var buttonRoot = vinylButtonCanvas != null ? vinylButtonCanvas : canvas.transform;

        RemoveObsoleteChild(panel.transform, "PlayableText");
        RemoveObsoleteChild(panel.transform, "CoverImage");

        var titleText = GetOrCreateText(panel.transform, "TitleText", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -120f), new Vector2(-48f, 75.3654f), 30f, out _);
        var authorText = GetOrCreateText(panel.transform, "AuthorText", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(-48f, 30f), 30f, out _);
        var albumText = GetOrCreateText(panel.transform, "AlbumText", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -250f), new Vector2(-48f, 30f), 30f, out _);
        var yearText = GetOrCreateText(panel.transform, "YearText", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0.5f, 0.5f), new Vector2(0f, -310f), new Vector2(-48f, 34.6054f), 30f, out _);
        var descriptionText = GetOrCreateText(panel.transform, "DescriptionText", new Vector2(0f, 1f),
            new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -625f), new Vector2(-48f, 520f), 22f, out _);
        descriptionText.alignment = TextAlignmentOptions.TopLeft;
        descriptionText.overflowMode = TextOverflowModes.Overflow;
        descriptionText.enableAutoSizing = true;
        descriptionText.fontSizeMin = 16f;
        descriptionText.fontSizeMax = 22f;

        // Add the display script to the panel and connect all generated UI references.
        var infoUI = panel.GetComponent<RecordInfoUI>();
        if (infoUI == null)
        {
            infoUI = panel.AddComponent<RecordInfoUI>();
        }

        infoUI.Configure(panel.gameObject, titleText, authorText, albumText, yearText, descriptionText);

        // Connect the panel and existing buttons to the vinyl state controller.
        var vinylSelectController = Object.FindFirstObjectByType<VinylSelectController>();
        if (vinylSelectController != null)
        {
            var selectionUI = buttonRoot.GetComponent<VinylSelectionUI>();
            if (selectionUI == null)
            {
                selectionUI = buttonRoot.gameObject.AddComponent<VinylSelectionUI>();
            }

            selectionUI.Configure(
                vinylSelectController,
                infoUI,
                FindDirectChild(buttonRoot, "Info"),
                FindDirectChild(buttonRoot, "CloseInfo"),
                FindDirectChild(buttonRoot, "BrowseMore"),
                FindDirectChild(buttonRoot, "Play"));
        }
        else
        {
            Debug.LogWarning("RecordMetadataUISetup: No VinylSelectController found in the scene.");
        }

        ApplyButtonColors(canvas.transform);
        ApplyButtonColors(vinylButtonCanvas);
        ApplyButtonLayout(canvas.transform);
        ApplyButtonLayout(vinylButtonCanvas);
        ApplyButtonStyle(GameObject.Find("HomeButton"), ExitButtonColor, ExitButtonHighlight, ExitButtonPressed,
            "Zum Start");

        // Mark the scene as changed so Unity knows it should be saved.
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = panel.gameObject;
        Debug.Log("Record metadata UI setup complete.");
    }

    private static GameObject FindDirectChild(Transform parent, string childName)
    {
        var child = parent.Find(childName);
        return child != null ? child.gameObject : null;
    }

    private static Transform FindSceneObjectTransform(string objectName)
    {
        var sceneObject = GameObject.Find(objectName);
        return sceneObject != null ? sceneObject.transform : null;
    }

    private static void ApplyButtonColors(Transform canvasTransform)
    {
        if (canvasTransform == null)
        {
            return;
        }

        ApplyButtonStyle(FindDirectChild(canvasTransform, "BrowseMore"), ExitButtonColor, ExitButtonHighlight,
            ExitButtonPressed, "Stöbern");
        ApplyButtonStyle(FindDirectChild(canvasTransform, "Back"), ExitButtonColor, ExitButtonHighlight,
            ExitButtonPressed, "Zurück");
        ApplyButtonStyle(FindDirectChild(canvasTransform, "CloseInfo"), ExitButtonColor, ExitButtonHighlight,
            ExitButtonPressed, "Schließen");
        ApplyButtonStyle(FindDirectChild(canvasTransform, "Previous"), ExitButtonColor, ExitButtonHighlight,
            ExitButtonPressed, "Zurück");
        ApplyButtonStyle(FindDirectChild(canvasTransform, "Info"), PositiveButtonColor, PositiveButtonHighlight,
            PositiveButtonPressed, "Info");
        ApplyButtonStyle(FindDirectChild(canvasTransform, "Play"), PositiveButtonColor, PositiveButtonHighlight,
            PositiveButtonPressed, "Abspielen");
        ApplyButtonStyle(FindDirectChild(canvasTransform, "Next"), PositiveButtonColor, PositiveButtonHighlight,
            PositiveButtonPressed, "Weiter");
    }

    private static void ApplyButtonStyle(GameObject buttonObject, Color normal, Color highlighted, Color pressed,
        string labelText = null)
    {
        if (buttonObject == null)
        {
            return;
        }

        if (buttonObject.TryGetComponent(out Image image))
        {
            image.color = normal;
        }

        if (buttonObject.TryGetComponent(out Button button))
        {
            var colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = highlighted;
            colors.pressedColor = pressed;
            colors.selectedColor = highlighted;
            colors.disabledColor = new Color(normal.r, normal.g, normal.b, 0.45f);
            button.colors = colors;
        }

        foreach (var label in buttonObject.GetComponentsInChildren<TMP_Text>(true))
        {
            label.color = Color.white;
            if (!string.IsNullOrEmpty(labelText))
            {
                label.text = labelText;
            }
        }
    }

    private static void ApplyButtonLayout(Transform canvasTransform)
    {
        if (canvasTransform == null)
        {
            return;
        }

        ConfigureButtonRect(FindDirectChild(canvasTransform, "Info"), TopRightPrimaryPosition);
        ConfigureButtonRect(FindDirectChild(canvasTransform, "CloseInfo"), TopRightPrimaryPosition);
        ConfigureButtonRect(FindDirectChild(canvasTransform, "Play"), TopRightPrimaryPosition);
        ConfigureButtonRect(FindDirectChild(canvasTransform, "Back"), TopRightSecondaryPosition);
    }

    private static void ConfigureButtonRect(GameObject buttonObject, Vector2 anchoredPosition)
    {
        if (buttonObject == null || !buttonObject.TryGetComponent(out RectTransform rect))
        {
            return;
        }

        rect.anchorMin = TopRightButtonAnchor;
        rect.anchorMax = TopRightButtonAnchor;
        rect.pivot = TopRightButtonPivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = ButtonSize;
    }

    private static void RemoveObsoleteChild(Transform parent, string childName)
    {
        var child = parent.Find(childName);
        if (child != null)
        {
            Object.DestroyImmediate(child.gameObject);
        }
    }

    // Creates the Canvas that contains UI elements, or reuses an existing one.
    private static Canvas GetOrCreateCanvas()
    {
        var existingObject = GameObject.Find(CanvasName);
        if (existingObject != null && existingObject.TryGetComponent(out Canvas existingCanvas))
        {
            ConfigureCanvas(existingCanvas);
            return existingCanvas;
        }

        var canvasGo = new GameObject(CanvasName);
        var canvas = canvasGo.AddComponent<Canvas>();
        ConfigureCanvas(canvas);
        return canvas;
    }

    // Keeps the UI proportional across Free Aspect, Full HD, and other screen resolutions.
    private static void ConfigureCanvas(Canvas canvas)
    {
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null)
        {
            scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        }

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (canvas.GetComponent<GraphicRaycaster>() == null)
        {
            canvas.gameObject.AddComponent<GraphicRaycaster>();
        }
    }

    // Creates the dark metadata background panel, or reuses it if it already exists.
    private static GameObject GetOrCreatePanel(Transform canvasTransform)
    {
        var panelTransform = canvasTransform.Find(PanelName);
        if (panelTransform != null)
        {
            ConfigurePanel(panelTransform.gameObject);
            return panelTransform.gameObject;
        }

        var panelGo = new GameObject(PanelName);
        panelGo.transform.SetParent(canvasTransform, false);
        ConfigurePanel(panelGo);

        return panelGo;
    }

    private static void ConfigurePanel(GameObject panelGo)
    {
        var rect = panelGo.GetComponent<RectTransform>();
        if (rect == null)
        {
            rect = panelGo.AddComponent<RectTransform>();
        }

        rect.anchorMin = PanelAnchor;
        rect.anchorMax = PanelAnchor;
        rect.pivot = PanelPivot;
        rect.anchoredPosition = PanelPosition;
        rect.sizeDelta = PanelSize;

        var image = panelGo.GetComponent<Image>();
        if (image == null)
        {
            image = panelGo.AddComponent<Image>();
        }

        image.color = new Color(0f, 0f, 0f, 0.65f);
    }

    // Creates or updates a TextMeshPro text field used by the metadata panel.
    private static TMP_Text GetOrCreateText(
        Transform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 sizeDelta,
        float fontSize,
        out bool created)
    {
        // If the text object already exists, reuse it instead of creating duplicates.
        var existing = parent.Find(name);
        created = existing == null;
        var textGo = existing != null ? existing.gameObject : new GameObject(name);

        if (created)
        {
            textGo.transform.SetParent(parent, false);
        }

        var rect = textGo.GetComponent<RectTransform>();
        if (rect == null)
        {
            rect = textGo.AddComponent<RectTransform>();
        }

        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;

        var text = textGo.GetComponent<TextMeshProUGUI>();
        if (text == null)
        {
            text = textGo.AddComponent<TextMeshProUGUI>();
            created = true;
        }

        if (created)
        {
            text.text = name;

            if (TMP_Settings.defaultFontAsset != null)
            {
                text.font = TMP_Settings.defaultFontAsset;
            }
        }

        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.color = new Color(0.95f, 0.95f, 0.95f, 1f);

        return text;
    }
}