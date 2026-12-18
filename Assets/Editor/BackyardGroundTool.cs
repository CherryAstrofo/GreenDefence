#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Adds a large walkable ground pad around the house so that stepping off the roof
/// lands on real ground instead of falling into the void.
///
/// The pad sits 2 cm below the meadow/front-floor terrains: where those terrains exist
/// they render on top (no z-fighting), and beyond them the pad continues the ground.
///
/// Runs once automatically after compilation, and can be rebuilt from
/// <c>CS423/Ground/Rebuild Backyard Ground Pad</c>.
/// </summary>
[InitializeOnLoad]
internal static class BackyardGroundTool
{
    private const string PadName = "BackyardGround";
    private const string MaterialFolder = "Assets/Materials";
    private const string MaterialPath = MaterialFolder + "/BackyardGround.mat";
    private const string PrefKey = "CS423.BackyardGroundDone.";

    private const float PadY = -0.02f;   // just below the terrain surface (y = 0)
    private const float MinPadSize = 60f;
    private const float Margin = 20f;    // extra ground around the house bounds

    static BackyardGroundTool()
    {
        EditorApplication.delayCall += AutoSetup;
    }

    [MenuItem("CS423/Ground/Rebuild Backyard Ground Pad")]
    private static void RebuildFromMenu()
    {
        if (Build(true))
        {
            Debug.Log("[Ground] Backyard ground pad rebuilt.");
        }
    }

    private static void AutoSetup()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (BuildPipeline.isBuildingPlayer) return;

        string key = PrefKey + Application.dataPath;
        if (EditorPrefs.GetBool(key, false)) return;

        if (Build(false))
        {
            EditorPrefs.SetBool(key, true);
        }
    }

    private static bool Build(bool force)
    {
        GameObject existing = GameObject.Find(PadName);
        if (existing != null && !force) return false;

        GameObject house = GameObject.Find("House");
        if (house == null)
        {
            Debug.LogWarning("[Ground] No GameObject named 'House' found; ground pad skipped.");
            return false;
        }

        Bounds bounds = ComputeRendererBounds(house);
        if (bounds.size == Vector3.zero)
        {
            bounds = new Bounds(house.transform.position + Vector3.up * 3f, new Vector3(10f, 6f, 10f));
        }

        float sizeX = Mathf.Max(MinPadSize, bounds.size.x + Margin * 2f);
        float sizeZ = Mathf.Max(MinPadSize, bounds.size.z + Margin * 2f);
        Vector3 center = new Vector3(bounds.center.x, PadY, bounds.center.z);

        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing);
        }

        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Plane);
        pad.name = PadName;
        pad.transform.SetPositionAndRotation(center, Quaternion.identity);
        pad.transform.localScale = new Vector3(sizeX / 10f, 1f, sizeZ / 10f);

        // Replace the primitive's mesh collider with a solid box whose top is at PadY.
        Collider oldCollider = pad.GetComponent<Collider>();
        if (oldCollider != null) Object.DestroyImmediate(oldCollider);

        BoxCollider box = pad.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, -0.5f, 0f);
        box.size = new Vector3(1f, 1f, 1f);

        Material material = LoadOrCreateMaterial(sizeX, sizeZ);
        MeshRenderer renderer = pad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;

        Undo.RegisterCreatedObjectUndo(pad, "Add Backyard Ground Pad");

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(pad.scene);
        Debug.Log("[Ground] Backyard ground pad '" + PadName + "' created: " +
                  sizeX.ToString("F1") + " x " + sizeZ.ToString("F1") + " m at " +
                  center.ToString("F1") + ". Save the scene (Ctrl+S).");
        return true;
    }

    private static Bounds ComputeRendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        bool found = false;
        Bounds bounds = new Bounds(root.transform.position, Vector3.zero);

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer) continue;

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return bounds;
    }

    private static Material LoadOrCreateMaterial(float sizeX, float sizeZ)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

        if (material == null)
        {
            EnsureFolder(MaterialFolder);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            material = new Material(shader);

            Texture2D grass = FindMeadowGrassTexture(out float tileSize);
            if (grass != null)
            {
                material.SetTexture("_BaseMap", grass);
                material.SetColor("_BaseColor", Color.white);
                tileSize = Mathf.Max(1f, tileSize);
            }
            else
            {
                Color green = new Color(0.29f, 0.44f, 0.18f);
                material.SetColor("_BaseColor", green);
                material.color = green;
                tileSize = 8f;
            }

            AssetDatabase.CreateAsset(material, MaterialPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ground] Created ground material at " + MaterialPath +
                      (grass != null ? " (terrain grass texture)." : " (flat green)."));
        }

        // Keep the texture density consistent with the current pad size.
        float tile = 8f;
        FindMeadowGrassTexture(out tile);
        tile = Mathf.Max(1f, tile);
        material.mainTextureScale = new Vector2(sizeX / tile, sizeZ / tile);

        EditorUtility.SetDirty(material);
        return material;
    }

    private static Texture2D FindMeadowGrassTexture(out float tileSize)
    {
        tileSize = 8f;

        Terrain terrain = null;
        foreach (Terrain candidate in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude))
        {
            if (candidate.name.Contains("Meadow") || candidate.name.Contains("Terrain"))
            {
                terrain = candidate;
                break;
            }
        }

        if (terrain == null || terrain.terrainData == null) return null;

        TerrainLayer[] layers = terrain.terrainData.terrainLayers;
        if (layers == null) return null;

        foreach (TerrainLayer layer in layers)
        {
            if (layer == null || layer.diffuseTexture == null) continue;
            tileSize = layer.tileSize.x;
            return layer.diffuseTexture;
        }

        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string name = System.IO.Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
