using System.Collections.Generic;
using System.IO;
using System.Linq;
using Interaction.util.ColorReveal;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor tool that creates the four Din A Testbild band members and their instruments for the
/// concert in the cellar, plus a separate test scene that shows them side by side.
/// </summary>
/// <remarks>
/// Run it through the menu Zensor → Band → Create Band Prefabs and Test Scene.
/// Assets that already exist are never overwritten, so the tool is safe to run again after
/// prefabs, materials or controllers were edited by hand. Delete an asset to let the tool rebuild it.
/// Instruments whose model is not in the project yet are skipped with a warning; add the model
/// and run the tool again to create them.
///
/// The band members are built like the other NPC prefabs (root object with ColorRevealToggle,
/// Rocketbox model as child with its own Animator Controller and FadeColor materials),
/// but without NPCController, NavMeshAgent, hitbox and dialogue UI, because the player
/// cannot interact with them. Instruments get the same color effect and no active colliders.
/// </remarks>
public static class BandPrefabBuilder
{
    /// <summary>Folder that contains one subfolder per Rocketbox avatar.</summary>
    private const string ModelsRoot = "Assets/NPC/Models/RocketBox";

    /// <summary>Folder for the generated band prefabs.</summary>
    private const string PrefabFolder = "Assets/NPC/Prefabs/Band";

    /// <summary>Folder for the generated instrument prefabs.</summary>
    private const string InstrumentPrefabFolder = "Assets/NPC/Prefabs/Band/Instruments";

    /// <summary>Folder with one subfolder per instrument (Model, Textures, Materials).</summary>
    private const string InstrumentsRoot = "Assets/NPC/Props/Band";

    /// <summary>Folder for the generated Animator Controllers.</summary>
    private const string ControllerFolder = "Assets/NPC/Animations/Band";

    /// <summary>
    /// Test scene for the band. It lies outside Assets/Scenes on purpose, so AutoLoadScenes
    /// never loads it into the main scene.
    /// </summary>
    private const string ScenePath = "Assets/NPC/Band/BandTest.unity";

    /// <summary>Name of the scene object that holds all instruments in the test scene.</summary>
    private const string InstrumentGroupName = "Instruments";

    /// <summary>
    /// Cola Lippke's materials. They already use the FadeColor shader with the right settings
    /// and serve as templates for the materials of the new avatars and the instruments.
    /// </summary>
    private const string TemplateMaterialFolder = "Assets/NPC/Models/RocketBox/Female_Adult_14/Materials";

    /// <summary>Looping Mixamo idle used as a placeholder until the instrument animations exist.</summary>
    private const string IdleClipPath = "Assets/NPC/Animations/Mixamo_Animations/Male_Adult_01@Standing Idle.fbx";

    /// <summary>Mic stand with round base from the loafbrr pack, close to stage photos from around 1980.</summary>
    private const string MicStandPrefabPath = "Assets/NPC/Props/Band/MicStand/prefab/MicStand/Mic_A_grp.prefab";

    /// <summary>Microphone that is placed into the mic stand.</summary>
    private const string MicrophonePrefabPath = "Assets/NPC/Props/Band/MicStand/prefab/Mic/Mic_A.prefab";

    /// <summary>Empty child of the mic stand that marks where the microphone sits.</summary>
    private const string MicPlaceName = "Mic_A_MicPlace";

    /// <summary>Color and normal texture of the mic stand pack.</summary>
    private const string MicStandColorTexturePath = "Assets/NPC/Props/Band/MicStand/Texture/MicStands/MicStands_Diffuse_2K.png";

    /// <summary>Normal map of the mic stand pack.</summary>
    private const string MicStandNormalTexturePath = "Assets/NPC/Props/Band/MicStand/Texture/MicStands/MicStands_Normal_2K.png";

    /// <summary>Distance between two band members in the test scene, in meters.</summary>
    private const float MemberSpacing = 1.2f;

    /// <summary>Distance between two instruments in the test scene, in meters.</summary>
    private const float InstrumentSpacing = 1.8f;

    /// <summary>
    /// Instruments are only rescaled when their size is off by more than this factor,
    /// which usually means the model was exported in centimeters instead of meters.
    /// </summary>
    private const float RescaleThreshold = 2f;

    /// <summary>One band member: the prefab to create and the Rocketbox avatar it uses.</summary>
    private readonly struct BandMember
    {
        /// <summary>Name of the prefab asset and its root object.</summary>
        public readonly string PrefabName;

        /// <summary>Name of the Rocketbox avatar folder below <see cref="ModelsRoot"/>.</summary>
        public readonly string ModelName;

        /// <summary>Name of the FBX file in the Export folder, without extension.</summary>
        public readonly string FbxName;

        /// <summary>Name used for the Animator Controller, so outfit variants can share one.</summary>
        public readonly string ControllerName;

        /// <summary>Whether the member is placed in the band row of a new test scene. False for outfit variants.</summary>
        public readonly bool InTestScene;

        /// <summary>
        /// Whether the model still needs a Humanoid rig and FadeColor materials.
        /// False for models that are already set up, like Cola's Female_Adult_14.
        /// </summary>
        public readonly bool PrepareModel;

        /// <summary>Creates a band member entry.</summary>
        /// <param name="prefabName">Name of the prefab asset.</param>
        /// <param name="modelName">Name of the Rocketbox avatar.</param>
        /// <param name="prepareModel">Whether the model still needs to be set up.</param>
        /// <param name="fbxName">FBX file name, when it differs from the folder name.</param>
        /// <param name="controllerName">Controller name, when it differs from the prefab name.</param>
        /// <param name="inTestScene">Whether the member is placed in a new test scene.</param>
        public BandMember(string prefabName, string modelName, bool prepareModel,
            string fbxName = null, string controllerName = null, bool inTestScene = true)
        {
            PrefabName = prefabName;
            ModelName = modelName;
            PrepareModel = prepareModel;
            FbxName = fbxName ?? modelName;
            ControllerName = controllerName ?? prefabName;
            InTestScene = inTestScene;
        }

        /// <summary>Path of the member's FBX file.</summary>
        public string FbxPath => $"{ModelsRoot}/{ModelName}/Export/{FbxName}.fbx";
    }

    /// <summary>One instrument built from an FBX model in its own folder below <see cref="InstrumentsRoot"/>.</summary>
    private readonly struct Instrument
    {
        /// <summary>Name of the prefab asset and its root object.</summary>
        public readonly string PrefabName;

        /// <summary>Subfolder below <see cref="InstrumentsRoot"/> with Model and Textures folders.</summary>
        public readonly string FolderName;

        /// <summary>Expected size of the largest side in meters, used to detect wrong export units.</summary>
        public readonly float ExpectedSize;

        /// <summary>
        /// Optional mapping from material name to texture set name, for models whose materials are not
        /// named like their textures (e.g. blinn2 → cymbals). Null when the names already match.
        /// </summary>
        public readonly Dictionary<string, string> TextureSets;

        /// <summary>
        /// Whether the instrument stands upright and floats at <see cref="HoverHeight"/>,
        /// like a guitar on a strap. Used for guitar and bass, which come lying flat.
        /// </summary>
        public readonly bool Upright;

        /// <summary>Creates an instrument entry.</summary>
        /// <param name="prefabName">Name of the prefab asset.</param>
        /// <param name="folderName">Subfolder of the instrument.</param>
        /// <param name="expectedSize">Expected size of the largest side in meters.</param>
        /// <param name="upright">Whether the instrument stands upright and floats.</param>
        /// <param name="textureSets">Optional mapping from material name to texture set name.</param>
        public Instrument(string prefabName, string folderName, float expectedSize, bool upright = false, Dictionary<string, string> textureSets = null)
        {
            PrefabName = prefabName;
            FolderName = folderName;
            ExpectedSize = expectedSize;
            Upright = upright;
            TextureSets = textureSets;
        }
    }

    /// <summary>The four band members from left to right in the test scene, plus outfit variants.</summary>
    private static readonly BandMember[] Members =
    {
        new BandMember("Band_C_Lippke", "Female_Adult_14", false),
        new BandMember("Band_G_Gut", "Female_Adult_05_PostPunk", true),
        new BandMember("Band_N_Norman", "Business_Male_01_PostPunk", true),
        new BandMember("Band_M_Eins", "Male_Adult_16_PostPunk", true, fbxName: "Male_Adult_16_PostPunk_Sweater"),

        // Outfit variant of Mark Eins with a T-shirt. Shares his controller and is not placed in the band row.
        new BandMember("Band_M_Eins_TShirt", "Male_Adult_16_PostPunk", true,
            controllerName: "Band_M_Eins", inTestScene: false),
    };

    /// <summary>Instruments built from FBX models. The mic stand is built separately from its prefab pack.</summary>
    private static readonly Instrument[] Instruments =
    {
        new Instrument("Band_Prop_Guitar", "Guitar", 1.0f, upright: true),
        new Instrument("Band_Prop_Bass", "Bass", 1.2f, upright: true),
        new Instrument("Band_Prop_Drums", "Drums", 1.8f, textureSets: new Dictionary<string, string>
        {
            // The drum kit uses default Maya material names. The mapping follows position and shape
            // of the parts: shells, cymbals high up, throne and stick bag low at the side,
            // stands reaching up to the cymbals, hardware sitting on the shells.
            { "phong5", "drums" },
            { "lambert2", "cymbals" },
            { "lambert1", "chair&sticksbag" },
            { "phongE1", "Metal_parts" },
            { "blinn2", "fasteners" },
            { "phong4", "Metal_parts" },
        }),
    };

    /// <summary>Height of the center of upright instruments above the floor, roughly where a guitar hangs when played.</summary>
    private const float HoverHeight = 1.0f;

    /// <summary>Name of the mic stand prefab.</summary>
    private const string MicStandPrefabName = "Band_Prop_MicStand";

    /// <summary>Expected height of the mic stand in meters.</summary>
    private const float MicStandExpectedSize = 1.5f;

    /// <summary>Creates all missing model settings, materials, controllers, prefabs and the test scene.</summary>
    [MenuItem("Zensor/Band/Create Band Prefabs and Test Scene")]
    public static void CreateAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        EnsureFolder(PrefabFolder);
        EnsureFolder(InstrumentPrefabFolder);
        EnsureFolder(ControllerFolder);

        List<GameObject> memberPrefabs = new List<GameObject>();

        foreach (BandMember member in Members)
        {
            string fbxPath = member.FbxPath;

            if (AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath) == null)
            {
                Debug.LogError($"BandPrefabBuilder: model not found at {fbxPath}. Nothing else was created.");
                return;
            }

            if (member.PrepareModel)
                PrepareModel(member.ModelName, fbxPath);

            AnimatorController controller = GetOrCreateController(member.ControllerName);
            GameObject prefab = GetOrCreatePrefab(member, fbxPath, controller);

            if (member.InTestScene)
                memberPrefabs.Add(prefab);
        }

        List<GameObject> instrumentPrefabs = new List<GameObject>();

        foreach (Instrument instrument in Instruments)
        {
            GameObject prefab = GetOrCreateInstrumentPrefab(instrument);
            if (prefab != null)
                instrumentPrefabs.Add(prefab);
        }

        GameObject micStand = GetOrCreateMicStandPrefab();
        if (micStand != null)
            instrumentPrefabs.Add(micStand);

        AssetDatabase.SaveAssets();
        CreateOrUpdateTestScene(memberPrefabs, instrumentPrefabs);

        Debug.Log("BandPrefabBuilder: band prefabs, instruments and test scene are ready.");
    }

    // ───────────────────────────── Band members ─────────────────────────────

    /// <summary>Sets the model to a Humanoid rig and gives it editable FadeColor materials.</summary>
    /// <param name="modelName">Name of the Rocketbox avatar.</param>
    /// <param name="fbxPath">Path of the model's FBX file.</param>
    private static void PrepareModel(string modelName, string fbxPath)
    {
        ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(fbxPath);

        // The Mixamo animations of the project are Humanoid, so every model needs a Humanoid rig.
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
        }

        string textureFolder = $"{ModelsRoot}/{modelName}/Textures";

        foreach (Material material in ExtractMaterials(fbxPath, $"{ModelsRoot}/{modelName}/Materials"))
        {
            // Rocketbox names the color texture like the material, e.g. f005_body → f005_body_color.tga.
            // The reworked _PostPunk models use PNG instead of TGA.
            Texture colorTexture = AssetDatabase.LoadAssetAtPath<Texture>($"{textureFolder}/{material.name}_color.tga")
                                   ?? AssetDatabase.LoadAssetAtPath<Texture>($"{textureFolder}/{material.name}_color.png");

            // Like Cola's materials: color texture only, no normal map.
            ApplyFadeColorTemplate(material, GetTemplateFor(material.name), colorTexture, null);
        }
    }

    /// <summary>Returns the member's Animator Controller and creates it with an idle state if it does not exist.</summary>
    /// <param name="prefabName">Name of the band prefab, used for the controller name.</param>
    /// <returns>The Animator Controller.</returns>
    private static AnimatorController GetOrCreateController(string prefabName)
    {
        string path = $"{ControllerFolder}/AC_{prefabName}.controller";

        AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (existing != null)
            return existing;

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);

        AnimationClip idleClip = AssetDatabase.LoadAllAssetsAtPath(IdleClipPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(clip => !clip.name.StartsWith("__preview__"));

        if (idleClip == null)
            Debug.LogWarning($"BandPrefabBuilder: idle clip not found in {IdleClipPath}. The Idle state stays empty.");

        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
        AnimatorState idleState = stateMachine.AddState("Idle");
        idleState.motion = idleClip;
        stateMachine.defaultState = idleState;

        return controller;
    }

    /// <summary>Returns the member's prefab and creates it if it does not exist.</summary>
    /// <param name="member">The band member.</param>
    /// <param name="fbxPath">Path of the member's model.</param>
    /// <param name="controller">The member's Animator Controller.</param>
    /// <returns>The prefab asset.</returns>
    private static GameObject GetOrCreatePrefab(BandMember member, string fbxPath, AnimatorController controller)
    {
        string path = $"{PrefabFolder}/{member.PrefabName}.prefab";

        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null)
            return existing;

        GameObject root = new GameObject(member.PrefabName);

        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath),
            root.transform
        );
        model.name = member.ModelName;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        Animator animator = model.GetComponent<Animator>();
        if (animator == null)
            animator = model.AddComponent<Animator>();

        if (animator.avatar == null)
            animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();

        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        AddColorReveal(root);

        return SaveAsPrefab(root, path);
    }

    // ───────────────────────────── Instruments ─────────────────────────────

    /// <summary>
    /// Returns the instrument's prefab and creates it from the first FBX in its Model folder if it does not exist.
    /// </summary>
    /// <param name="instrument">The instrument.</param>
    /// <returns>The prefab asset, or null when the model is not in the project yet.</returns>
    private static GameObject GetOrCreateInstrumentPrefab(Instrument instrument)
    {
        string path = $"{InstrumentPrefabFolder}/{instrument.PrefabName}.prefab";
        string folder = $"{InstrumentsRoot}/{instrument.FolderName}";
        string modelFolder = $"{folder}/Model";
        string fbxPath = AssetDatabase.IsValidFolder(modelFolder)
            ? AssetDatabase.FindAssets("t:Model", new[] { modelFolder })
                .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
                .FirstOrDefault(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
            : null;

        // The upright check reads the vertices, which needs Read/Write on the model.
        if (instrument.Upright && !string.IsNullOrEmpty(fbxPath))
            EnsureReadable(fbxPath);

        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null)
        {
            // Prefabs from an earlier run are only corrected, never rebuilt.
            if (instrument.Upright)
                MakeUprightInPrefab(path);

            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        if (string.IsNullOrEmpty(fbxPath))
        {
            Debug.LogWarning($"BandPrefabBuilder: no FBX found in {modelFolder}. {instrument.PrefabName} was skipped.");
            return null;
        }

        string textureFolder = $"{folder}/Textures";

        foreach (Material material in ExtractMaterials(fbxPath, $"{folder}/Materials"))
        {
            string textureSet = instrument.TextureSets != null && instrument.TextureSets.TryGetValue(material.name, out string mapped)
                ? mapped
                : material.name;

            ApplyFadeColorTemplate(
                material,
                GetTemplateFor("body"),
                FindTexture(textureFolder, textureSet, "color", "diffuse", "albedo"),
                FindTexture(textureFolder, textureSet, "normal")
            );
        }

        GameObject root = new GameObject(instrument.PrefabName);
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath),
            root.transform
        );
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;

        FixScale(root, model.transform, instrument.ExpectedSize, instrument.PrefabName);
        if (instrument.Upright)
            MakeUpright(root, model.transform, instrument.PrefabName);
        DisablePhysics(root);
        AddColorReveal(root);

        return SaveAsPrefab(root, path);
    }

    /// <summary>Turns on Read/Write for a model so its vertices can be read in the editor.</summary>
    /// <param name="fbxPath">Path of the model asset.</param>
    private static void EnsureReadable(string fbxPath)
    {
        if (AssetImporter.GetAtPath(fbxPath) is ModelImporter importer && !importer.isReadable)
        {
            importer.isReadable = true;
            importer.SaveAndReimport();
        }
    }

    /// <summary>Opens an existing instrument prefab, makes it upright if needed and saves it.</summary>
    /// <param name="path">Path of the prefab asset.</param>
    private static void MakeUprightInPrefab(string path)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(path);

        try
        {
            if (contents.transform.childCount > 0 &&
                MakeUpright(contents, contents.transform.GetChild(0), contents.name))
            {
                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    /// <summary>
    /// Stands a lying instrument up: the longest side points up, the flat side faces the front (Z),
    /// the wide body is at the bottom, and the center floats at <see cref="HoverHeight"/>.
    /// Does nothing when the instrument already stands that way.
    /// </summary>
    /// <param name="root">The prefab root, which must sit at the origin without rotation.</param>
    /// <param name="model">The child that gets rotated and moved.</param>
    /// <param name="label">Name used in the log message.</param>
    /// <returns>True when the instrument was changed.</returns>
    private static bool MakeUpright(GameObject root, Transform model, string label)
    {
        if (!TryGetBounds(root, out Bounds bounds))
            return false;

        bool standsUp = bounds.size.y >= bounds.size.x && bounds.size.y >= bounds.size.z;
        bool floats = Mathf.Abs(bounds.center.y - HoverHeight) < 0.05f &&
                      new Vector2(bounds.center.x, bounds.center.z).magnitude < 0.05f;

        bool changed = false;

        if (!standsUp)
        {
            Vector3 size = bounds.size;
            int longest = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            int thinnest = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;

            // Maps the longest axis to up and the thinnest axis to forward.
            RotateAroundRoot(model, Quaternion.Inverse(Quaternion.LookRotation(Axis(thinnest), Axis(longest))));
            changed = true;
        }

        // Checked on every run, so an instrument that was stood up head down gets turned around.
        if (IsWideEndOnTop(root))
        {
            RotateAroundRoot(model, Quaternion.AngleAxis(180f, Vector3.forward));
            changed = true;
        }

        if (!changed && floats)
            return false;

        TryGetBounds(root, out bounds);
        model.localPosition += new Vector3(-bounds.center.x, HoverHeight - bounds.center.y, -bounds.center.z);

        Debug.Log($"BandPrefabBuilder: {label} now stands upright and floats at {HoverHeight} m.");
        return true;
    }

    /// <summary>Rotates a child around the origin of its parent.</summary>
    /// <param name="model">The child.</param>
    /// <param name="rotation">The rotation in parent space.</param>
    private static void RotateAroundRoot(Transform model, Quaternion rotation)
    {
        model.localPosition = rotation * model.localPosition;
        model.localRotation = rotation * model.localRotation;
    }

    /// <summary>Returns the unit vector of an axis index (0 = X, 1 = Y, 2 = Z).</summary>
    /// <param name="index">The axis index.</param>
    /// <returns>The axis.</returns>
    private static Vector3 Axis(int index)
    {
        return index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;
    }

    /// <summary>
    /// Checks whether the wide end of an upright instrument (the body of a guitar) is at the top,
    /// by comparing the width of the top and the bottom quarter of all vertices.
    /// </summary>
    /// <param name="root">The prefab root.</param>
    /// <returns>True when the top is wider than the bottom.</returns>
    private static bool IsWideEndOnTop(GameObject root)
    {
        List<Vector3> points = new List<Vector3>();

        foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            AddVertices(points, filter.sharedMesh, filter.transform);

        foreach (SkinnedMeshRenderer skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            AddVertices(points, skinned.sharedMesh, skinned.transform);

        if (points.Count == 0)
            return false;

        float minY = points.Min(p => p.y);
        float maxY = points.Max(p => p.y);
        float quarter = (maxY - minY) / 4f;

        return Width(points.Where(p => p.y >= maxY - quarter)) > Width(points.Where(p => p.y <= minY + quarter));
    }

    /// <summary>Adds the vertices of a mesh in root space to a list.</summary>
    /// <param name="points">The list.</param>
    /// <param name="mesh">The mesh, or null.</param>
    /// <param name="transform">Transform of the mesh's object.</param>
    private static void AddVertices(List<Vector3> points, Mesh mesh, Transform transform)
    {
        if (mesh == null)
            return;

        if (!mesh.isReadable)
        {
            Debug.LogWarning($"BandPrefabBuilder: {mesh.name} is not readable, so the top and bottom of the instrument cannot be detected.");
            return;
        }

        points.AddRange(mesh.vertices.Select(vertex => transform.TransformPoint(vertex)));
    }

    /// <summary>Returns the extent of points along X.</summary>
    /// <param name="points">The points.</param>
    /// <returns>The width, or 0 for no points.</returns>
    private static float Width(IEnumerable<Vector3> points)
    {
        List<float> xs = points.Select(p => p.x).ToList();
        return xs.Count == 0 ? 0f : xs.Max() - xs.Min();
    }

    /// <summary>Combines the bounds of all renderers below a root object.</summary>
    /// <param name="root">The root object.</param>
    /// <param name="bounds">The combined bounds in world space.</param>
    /// <returns>False when there are no renderers.</returns>
    private static bool TryGetBounds(GameObject root, out Bounds bounds)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bounds = default;

        if (renderers.Length == 0)
            return false;

        bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
            bounds.Encapsulate(renderer.bounds);

        return true;
    }

    /// <summary>
    /// Returns the mic stand prefab and creates it from the loafbrr pack if it does not exist:
    /// stand with round base, microphone in the holder and one FadeColor material for all parts.
    /// </summary>
    /// <returns>The prefab asset, or null when the pack is not in the project.</returns>
    private static GameObject GetOrCreateMicStandPrefab()
    {
        string path = $"{InstrumentPrefabFolder}/{MicStandPrefabName}.prefab";

        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null)
            return existing;

        GameObject standAsset = AssetDatabase.LoadAssetAtPath<GameObject>(MicStandPrefabPath);
        GameObject micAsset = AssetDatabase.LoadAssetAtPath<GameObject>(MicrophonePrefabPath);

        if (standAsset == null || micAsset == null)
        {
            Debug.LogWarning($"BandPrefabBuilder: mic stand pack not found below {InstrumentsRoot}/MicStand. {MicStandPrefabName} was skipped.");
            return null;
        }

        Material material = GetOrCreateMicStandMaterial();

        GameObject root = new GameObject(MicStandPrefabName);
        GameObject stand = (GameObject)PrefabUtility.InstantiatePrefab(standAsset, root.transform);
        stand.transform.localPosition = Vector3.zero;
        stand.transform.localRotation = Quaternion.identity;

        Transform micPlace = stand.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == MicPlaceName);
        if (micPlace == null)
            Debug.LogWarning($"BandPrefabBuilder: {MicPlaceName} not found. The microphone is placed at the stand's origin.");

        GameObject microphone = (GameObject)PrefabUtility.InstantiatePrefab(micAsset, micPlace != null ? micPlace : stand.transform);
        microphone.transform.localPosition = Vector3.zero;
        microphone.transform.localRotation = Quaternion.identity;

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();

        FixScale(root, stand.transform, MicStandExpectedSize, MicStandPrefabName);
        DisablePhysics(root);
        AddColorReveal(root);

        return SaveAsPrefab(root, path);
    }

    /// <summary>Returns the FadeColor material of the mic stand and creates it if it does not exist.</summary>
    /// <returns>The material.</returns>
    private static Material GetOrCreateMicStandMaterial()
    {
        string path = $"{InstrumentsRoot}/MicStand/material/M_MicStand_FadeColor.mat";

        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
            return existing;

        Material template = GetTemplateFor("body");
        Material material = new Material(template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit"));
        AssetDatabase.CreateAsset(material, path);

        ApplyFadeColorTemplate(
            material,
            template,
            AssetDatabase.LoadAssetAtPath<Texture>(MicStandColorTexturePath),
            AssetDatabase.LoadAssetAtPath<Texture>(MicStandNormalTexturePath)
        );

        return material;
    }

    /// <summary>
    /// Rescales a model when its size is far away from the expected size,
    /// for example after an export in centimeters. Models with a plausible size are left as they are.
    /// </summary>
    /// <param name="root">The prefab root, used to measure the renderers.</param>
    /// <param name="model">The child that gets scaled.</param>
    /// <param name="expectedSize">Expected size of the largest side in meters.</param>
    /// <param name="label">Name used in the log message.</param>
    private static void FixScale(GameObject root, Transform model, float expectedSize, string label)
    {
        if (!TryGetBounds(root, out Bounds bounds))
            return;

        float largestSide = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        if (largestSide <= 0f)
            return;

        float ratio = largestSide / expectedSize;
        if (ratio < RescaleThreshold && ratio > 1f / RescaleThreshold)
            return;

        model.localScale *= expectedSize / largestSide;
        Debug.Log($"BandPrefabBuilder: {label} was {largestSide:0.###} m large and was scaled to about {expectedSize} m.");
    }

    /// <summary>
    /// Turns off colliders and rigidbody physics, so props neither fall down nor catch clicks.
    /// The components are disabled instead of removed, because they belong to nested prefabs.
    /// </summary>
    /// <param name="root">The prefab root.</param>
    private static void DisablePhysics(GameObject root)
    {
        foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
    }

    /// <summary>
    /// Finds a texture in a folder whose name contains the material name and one of the given keywords.
    /// Falls back to the only matching texture in the folder when the names do not match.
    /// </summary>
    /// <param name="folder">Folder that contains the textures.</param>
    /// <param name="materialName">Name of the material.</param>
    /// <param name="keywords">Keywords such as "color" or "normal".</param>
    /// <returns>The texture, or null when none fits.</returns>
    private static Texture FindTexture(string folder, string materialName, params string[] keywords)
    {
        if (!AssetDatabase.IsValidFolder(folder))
            return null;

        List<string> candidates = AssetDatabase.FindAssets("t:Texture", new[] { folder })
            .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
            .Where(p => keywords.Any(k => Normalize(Path.GetFileNameWithoutExtension(p)).Contains(k)))
            .ToList();

        string materialKey = Normalize(materialName);
        string match = candidates.FirstOrDefault(p => Normalize(Path.GetFileNameWithoutExtension(p)).StartsWith(materialKey))
            ?? (candidates.Count == 1 ? candidates[0] : null);

        return match != null ? AssetDatabase.LoadAssetAtPath<Texture>(match) : null;
    }

    /// <summary>Lowercases a name and removes everything except letters and digits.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The normalized name.</returns>
    private static string Normalize(string name)
    {
        return new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    }

    // ───────────────────────────── Shared helpers ─────────────────────────────

    /// <summary>Moves the materials out of an FBX into a folder, so they can be edited.</summary>
    /// <param name="fbxPath">Path of the FBX file.</param>
    /// <param name="materialFolder">Folder for the extracted materials.</param>
    /// <returns>The newly extracted materials. Already existing ones are not returned, so they keep their edits.</returns>
    private static List<Material> ExtractMaterials(string fbxPath, string materialFolder)
    {
        EnsureFolder(materialFolder);

        List<string> extractedPaths = new List<string>();

        foreach (Material embedded in AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>())
        {
            string destination = $"{materialFolder}/{SafeFileName(embedded.name)}.mat";

            if (AssetDatabase.LoadAssetAtPath<Material>(destination) != null)
                continue;

            string error = AssetDatabase.ExtractAsset(embedded, destination);

            if (string.IsNullOrEmpty(error))
                extractedPaths.Add(destination);
            else
                Debug.LogWarning($"BandPrefabBuilder: could not extract {embedded.name}: {error}");
        }

        if (extractedPaths.Count > 0)
        {
            // Same pattern as Unity's own "Extract Materials" button: write the remap, then reimport once.
            AssetDatabase.WriteImportSettingsIfDirty(fbxPath);
            AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
        }

        return extractedPaths
            .Select(path => AssetDatabase.LoadAssetAtPath<Material>(path))
            .Where(material => material != null)
            .ToList();
    }

    /// <summary>Returns Cola's material for the given part (head, opacity or body) as a template.</summary>
    /// <param name="materialName">Name of the material that needs a template.</param>
    /// <returns>The template material, or null when it is missing.</returns>
    private static Material GetTemplateFor(string materialName)
    {
        string suffix = materialName.Contains("_head") ? "head"
            : materialName.Contains("_opacity") ? "opacity"
            : "body";

        Material template = AssetDatabase.LoadAssetAtPath<Material>($"{TemplateMaterialFolder}/f017_{suffix}.mat");

        if (template == null)
            Debug.LogWarning($"BandPrefabBuilder: template material f017_{suffix} not found.");

        return template;
    }

    /// <summary>
    /// Copies shader and settings from a FadeColor template and sets the given textures,
    /// so the object is gray by default and fades into color like the other NPCs.
    /// </summary>
    /// <param name="material">The material to convert.</param>
    /// <param name="template">The FadeColor template.</param>
    /// <param name="colorTexture">Color texture, or null.</param>
    /// <param name="normalTexture">Normal map, or null.</param>
    private static void ApplyFadeColorTemplate(Material material, Material template, Texture colorTexture, Texture normalTexture)
    {
        if (material == null || template == null)
            return;

        material.shader = template.shader;
        material.CopyPropertiesFromMaterial(template);
        material.shaderKeywords = template.shaderKeywords;
        material.renderQueue = template.renderQueue;
        material.SetOverrideTag("RenderType", template.GetTag("RenderType", false));

        material.SetTexture("_BaseMap", colorTexture);
        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", colorTexture);

        if (normalTexture != null)
        {
            MarkAsNormalMap(normalTexture);

            if (material.HasProperty("_BumpMap"))
                material.SetTexture("_BumpMap", normalTexture);
            if (material.HasProperty("_NormalMap"))
                material.SetTexture("_NormalMap", normalTexture);
        }

        if (colorTexture == null)
            Debug.LogWarning($"BandPrefabBuilder: no color texture found for {material.name}.");

        EditorUtility.SetDirty(material);
    }

    /// <summary>Sets a texture's import type to Normal map, which Unity needs to read it correctly.</summary>
    /// <param name="texture">The normal map.</param>
    private static void MarkAsNormalMap(Texture texture)
    {
        string path = AssetDatabase.GetAssetPath(texture);

        if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
    }

    /// <summary>Adds the color effect of the other NPCs to a prefab root, including all child renderers.</summary>
    /// <param name="root">The prefab root.</param>
    private static void AddColorReveal(GameObject root)
    {
        ColorRevealToggle colorReveal = root.AddComponent<ColorRevealToggle>();
        SerializedObject serializedReveal = new SerializedObject(colorReveal);
        serializedReveal.FindProperty("includeChildRenderers").boolValue = true;
        serializedReveal.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Saves a temporary scene object as a prefab asset and removes the temporary object.</summary>
    /// <param name="root">The temporary object.</param>
    /// <param name="path">Path of the new prefab asset.</param>
    /// <returns>The prefab asset.</returns>
    private static GameObject SaveAsPrefab(GameObject root, string path)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>Replaces characters that are not allowed in file names.</summary>
    /// <param name="name">The name.</param>
    /// <returns>A name that can be used as a file name.</returns>
    private static string SafeFileName(string name)
    {
        return Path.GetInvalidFileNameChars().Aggregate(name, (current, c) => current.Replace(c, '_'));
    }

    // ───────────────────────────── Test scene ─────────────────────────────

    /// <summary>
    /// Creates the test scene with the band if it does not exist yet,
    /// and adds every instrument that is not in the scene yet. Nothing that is already in the scene is moved.
    /// </summary>
    /// <param name="memberPrefabs">The band prefabs, from left to right.</param>
    /// <param name="instrumentPrefabs">The instrument prefabs.</param>
    private static void CreateOrUpdateTestScene(List<GameObject> memberPrefabs, List<GameObject> instrumentPrefabs)
    {
        Scene scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null
            ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
            : CreateTestScene(memberPrefabs);

        GameObject group = scene.GetRootGameObjects().FirstOrDefault(o => o.name == InstrumentGroupName);
        if (group == null)
        {
            group = new GameObject(InstrumentGroupName);
            SceneManager.MoveGameObjectToScene(group, scene);

            // Right of the band, so the instruments do not hide anyone.
            float bandHalfWidth = (Members.Count(m => m.InTestScene) - 1) * MemberSpacing / 2f;
            group.transform.position = new Vector3(bandHalfWidth + InstrumentSpacing, 0f, 0f);
        }

        int slot = group.transform.childCount;

        HashSet<string> namesInScene = new HashSet<string>();
        foreach (Transform child in group.transform)
            namesInScene.Add(child.name);

        foreach (GameObject prefab in instrumentPrefabs)
        {
            if (namesInScene.Contains(prefab.name))
                continue;

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
            instance.transform.localPosition = new Vector3(slot * InstrumentSpacing, 0f, 0f);
            instance.transform.localRotation = Quaternion.identity;
            slot++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    /// <summary>Creates the test scene with floor, light, camera and all band members.</summary>
    /// <param name="prefabs">The band prefabs, from left to right.</param>
    /// <returns>The new scene.</returns>
    private static Scene CreateTestScene(List<GameObject> prefabs)
    {
        EnsureFolder(Path.GetDirectoryName(ScenePath)?.Replace('\\', '/'));

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";

        float startX = -(prefabs.Count - 1) * MemberSpacing / 2f;
        Vector3 facing = Vector3.forward;

        for (int i = 0; i < prefabs.Count; i++)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], scene);
            instance.transform.position = new Vector3(startX + i * MemberSpacing, 0f, 0f);

            if (i == 0)
                facing = GetFacingDirection(instance);
        }

        // Put the camera in front of the band, whichever way the Rocketbox models face.
        Camera camera = Object.FindFirstObjectByType<Camera>();
        if (camera != null)
        {
            camera.transform.position = facing * 4.5f + Vector3.up * 1.5f;
            camera.transform.LookAt(new Vector3(0f, 1.1f, 0f));
        }

        EditorSceneManager.SaveScene(scene, ScenePath);
        return scene;
    }

    /// <summary>Estimates the direction a character faces from its foot and toe bones.</summary>
    /// <param name="character">The character instance.</param>
    /// <returns>The horizontal facing direction, or Vector3.forward if the bones are not available.</returns>
    private static Vector3 GetFacingDirection(GameObject character)
    {
        Animator animator = character.GetComponentInChildren<Animator>();

        if (animator == null || !animator.isHuman)
            return Vector3.forward;

        Transform foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform toes = animator.GetBoneTransform(HumanBodyBones.LeftToes);

        if (foot == null || toes == null)
            return Vector3.forward;

        Vector3 direction = Vector3.ProjectOnPlane(toes.position - foot.position, Vector3.up);

        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
    }

    /// <summary>Creates a folder and its missing parent folders inside the Assets folder.</summary>
    /// <param name="folder">Project-relative folder path, e.g. Assets/NPC/Prefabs/Band.</param>
    private static void EnsureFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder))
            return;

        string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}
