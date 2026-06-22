using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

public class GeneratedGame : MonoBehaviour
{
    private enum ToolKind
    {
        AddSand,
        DigSand,
        CompressSand,
        AddWater
    }

    private enum CellType : byte
    {
        Empty,
        LooseSand,
        SettledSand,
        FirmSand,
        DenseSand,
        Rock,
        MoldedSand
    }

    private static readonly int[] SandDiagDx = { 1, -1, 0, 0, 1, -1, 1, -1 };
    private static readonly int[] SandDiagDz = { 0, 0, 1, -1, 1, 1, -1, -1 };
    private static readonly int[] WaterLateralDx = { 1, -1, 0, 0, 1, -1, 1, -1 };
    private static readonly int[] WaterLateralDz = { 0, 0, 1, -1, 1, 1, -1, -1 };
    private static readonly int[] BucketStampHeights =
    {
        0, 3, 3, 3, 0,
        3, 3, 3, 3, 3,
        3, 3, 3, 3, 3,
        3, 3, 3, 3, 3,
        0, 3, 3, 3, 0
    };

    private static GeneratedGame instance;

    private const int GridSizeX = 56;
    private const int GridSizeY = 22;
    private const int GridSizeZ = 42;

    private const int TargetFrameRate = 240;
    private const int WaterPassesPerStep = 2;
    private const int WaterRenderScale = 2;
    private const int BucketSpan = 5;
    private const int BucketHalfSpan = BucketSpan / 2;
    private const float BucketVisualRadius = 0.74f;
    private const float BucketVisualHeight = 0.46f;
    private const float BucketWallThickness = 0.05f;
    private const float BucketFloorHeight = 0.04f;

    private const float CellSize = 0.3f;
    private const float CellHeight = 0.14f;
    private const float SimulationStep = 0.03f;
    private const float BrushApplyCooldownMax = 0.04f;
    private const float WaveDuration = 6.2f;
    private const float CoreNormalizedX = 0.5f;
    private const float CoreNormalizedZ = 0.18f;

    private const float MinCameraPitch = 30f;
    private const float MaxCameraPitch = 78f;
    private const float MinCameraDistance = 8f;
    private const float MaxCameraDistance = 30f;
    private const float CameraPanSpeed = 11f;
    private const float CameraRotateSpeed = 0.18f;
    private const float CameraPitchSpeed = 0.12f;
    private const float CameraDragMoveSpeed = 0.026f;

    private readonly string title = "Sand Castle Friends";
    private readonly string objective = "Water now flows downhill by surface height and washes sand down the slope.";
    private readonly string templateNote = "Dot water is out for now. We keep sand layers, but water is a column flow with erosion.";

    private byte[] cells;
    private int[] movedStep;
    private int[] collapseVisit;
    private float[] waterAmount;
    private float[] waterDelta;
    private float[] sourceWaterLevel;
    private float[] sandDetailA;
    private float[] sandDetailB;

    private Camera gameCamera;
    private GameObject sceneRoot;
    private GameObject sandSurface;
    private GameObject waterSurface;
    private GameObject seaBlock;
    private GameObject waveFront;
    private GameObject coreFlagRoot;
    private GameObject preview;
    private GameObject previewFill;

    private Mesh sandMesh;
    private Mesh waterMesh;
    private MeshRenderer sandRenderer;
    private MeshRenderer waterRenderer;
    private Texture2D sandTexture;
    private Texture2D waterTexture;
    private Vector3[] sandVertices;
    private Vector2[] sandUvs;
    private int[] sandTriangles;
    private Vector3[] waterVertices;
    private Vector2[] waterUvs;
    private int[] waterTriangles;
    private Color[] sandPixels;
    private Color[] waterPixels;

    private ToolKind activeTool = ToolKind.AddSand;
    private Vector3 cameraFocus = new Vector3(0f, 0f, 0.2f);
    private Vector3 lastMousePosition;
    private Vector3 hoverWorldPoint;
    private float cameraYaw = 36f;
    private float cameraPitch = 58f;
    private float cameraDistance = 18f;
    private float brushApplyCooldown;
    private float simulationAccumulator;
    private float waveTimeRemaining;

    private readonly int[] bucketPayloadHeights = new int[BucketStampHeights.Length];
    private readonly List<int> collapseFrontier = new List<int>(128);
    private readonly List<int> collapseCluster = new List<int>(128);
    private CellType bucketPackType = CellType.FirmSand;
    private int hoverX;
    private int hoverZ;
    private int simulationStepId;
    private int bucketFill;
    private int collapseVisitId;

    private bool hasHover;
    private bool sandVisualDirty;
    private bool waterVisualDirty;
    private bool simulationFlip;
    private bool waterMeshLayoutDirty = true;
    private bool waterNeedsNormals;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        if (instance != null || FindAnyObjectByType<GeneratedGame>() != null)
        {
            return;
        }

        var host = new GameObject("GeneratedGame");
        DontDestroyOnLoad(host);
        host.AddComponent<GeneratedGame>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        useGUILayout = false;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;
        SelfCheck();
        BuildScene();
        StartNewSession();
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    private void Update()
    {
        HandleToolHotkeys();
        HandleCamera();
        UpdateHover();

        if (Input.GetKeyDown(KeyCode.R))
        {
            StartNewSession();
        }

        if (Input.GetKeyDown(KeyCode.Space))
        {
            TriggerWavePulse();
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            QuitGame();
        }

        brushApplyCooldown = Mathf.Max(0f, brushApplyCooldown - Time.deltaTime);
        HandleToolInput();

        simulationAccumulator += Time.deltaTime;
        while (simulationAccumulator >= SimulationStep)
        {
            simulationAccumulator -= SimulationStep;
            StepSandSimulation(SimulationStep);
        }

        UpdateWaveVisual();
        if (sandVisualDirty || waterVisualDirty)
        {
            SyncSandVisuals();
        }

        UpdatePreview();
    }

    private void SelfCheck()
    {
        Debug.Assert(GridSizeX > 8 && GridSizeY > 4 && GridSizeZ > 8, "Dot grid must be valid.");
        Debug.Assert(CellSize > 0f && CellHeight > 0f, "Cell size must be valid.");
        Debug.Assert(BucketStampHeights.Length == BucketSpan * BucketSpan, "Bucket mold must match span.");
        Debug.Assert(DiagonalSlideChance(CellType.DenseSand, 0) < DiagonalSlideChance(CellType.LooseSand, 0), "Dense sand should spread less than loose sand.");
        Debug.Assert(DiagonalSlideChance(CellType.LooseSand, 3) > DiagonalSlideChance(CellType.LooseSand, 0), "Nearby water should make loose sand easier to carry.");
        Debug.Assert(ErosionChance(CellType.LooseSand, 0.9f, 0.4f) > ErosionChance(CellType.DenseSand, 0.9f, 0.4f), "Loose sand should erode faster than dense sand.");
        Debug.Assert(ErosionChance(CellType.Rock, 1.4f, 0.8f) <= 0.01f, "Rock should resist erosion.");
    }

    private void BuildScene()
    {
        ClearGeneratedScene();

        sceneRoot = new GameObject("GeneratedGameScene");
        sceneRoot.transform.SetParent(transform, false);

        CreateEnvironment();
        CreateSandSurface();
        CreateCoreFlag();
        CreatePreview();
        CreateCamera();
        CreateLight();
    }

    private void ClearGeneratedScene()
    {
        if (sceneRoot != null)
        {
            Destroy(sceneRoot);
            sceneRoot = null;
        }

        foreach (var existingCamera in FindObjectsByType<Camera>(FindObjectsInactive.Exclude))
        {
            if (existingCamera != null && existingCamera.gameObject != gameObject)
            {
                Destroy(existingCamera.gameObject);
            }
        }

        foreach (var existingLight in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (existingLight != null)
            {
                Destroy(existingLight.gameObject);
            }
        }
    }

    private void CreateEnvironment()
    {
        var beach = GameObject.CreatePrimitive(PrimitiveType.Plane);
        beach.name = "BeachBase";
        beach.transform.SetParent(sceneRoot.transform, false);
        beach.transform.position = new Vector3(0f, -0.08f, 0f);
        beach.transform.localScale = new Vector3(3.6f, 1f, 2.8f);
        Paint(beach, new Color(0.94f, 0.79f, 0.54f));

        seaBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
        seaBlock.name = "SeaBlock";
        seaBlock.transform.SetParent(sceneRoot.transform, false);
        seaBlock.transform.position = new Vector3(0f, 0.16f, GridLocalZ(GridSizeZ - 1) + 2.2f);
        seaBlock.transform.localScale = new Vector3(24f, 0.36f, 7f);
        Paint(seaBlock, new Color(0.33f, 0.56f, 0.73f));
        Destroy(seaBlock.GetComponent<Collider>());

        waveFront = GameObject.CreatePrimitive(PrimitiveType.Cube);
        waveFront.name = "WaveFront";
        waveFront.transform.SetParent(sceneRoot.transform, false);
        waveFront.transform.position = new Vector3(0f, 0.44f, GridLocalZ(GridSizeZ - 2));
        waveFront.transform.localScale = new Vector3(GridSizeX * CellSize, 0.42f, CellSize * 1.3f);
        Paint(waveFront, new Color(0.42f, 0.68f, 0.82f));
        Destroy(waveFront.GetComponent<Collider>());
    }

    private void CreateSandSurface()
    {
        sandSurface = new GameObject("SandSurface");
        sandSurface.transform.SetParent(sceneRoot.transform, false);

        var filter = sandSurface.AddComponent<MeshFilter>();
        sandRenderer = sandSurface.AddComponent<MeshRenderer>();

        sandMesh = new Mesh();
        sandMesh.name = "SandSurfaceMesh";
        sandMesh.MarkDynamic();
        filter.sharedMesh = sandMesh;

        sandRenderer.sharedMaterial = CreateMaterial(new Color(0.86f, 0.73f, 0.48f));

        var vertexCount = (GridSizeX + 1) * (GridSizeZ + 1);
        sandVertices = new Vector3[vertexCount];
        sandUvs = new Vector2[vertexCount];
        sandTriangles = new int[GridSizeX * GridSizeZ * 6];
        sandPixels = new Color[GridSizeX * GridSizeZ];

        var vertexIndex = 0;
        for (var z = 0; z <= GridSizeZ; z++)
        {
            for (var x = 0; x <= GridSizeX; x++)
            {
                sandVertices[vertexIndex] = new Vector3(VertexLocalX(x), 0f, VertexLocalZ(z));
                sandUvs[vertexIndex] = new Vector2((float)x / GridSizeX, (float)z / GridSizeZ);
                vertexIndex++;
            }
        }

        var triangleIndex = 0;
        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                var a = x + (GridSizeX + 1) * z;
                var b = a + 1;
                var c = a + GridSizeX + 1;
                var d = c + 1;

                sandTriangles[triangleIndex++] = a;
                sandTriangles[triangleIndex++] = c;
                sandTriangles[triangleIndex++] = b;
                sandTriangles[triangleIndex++] = b;
                sandTriangles[triangleIndex++] = c;
                sandTriangles[triangleIndex++] = d;
            }
        }

        sandTexture = new Texture2D(GridSizeX, GridSizeZ, TextureFormat.RGBA32, false);
        sandTexture.filterMode = FilterMode.Bilinear;
        sandTexture.wrapMode = TextureWrapMode.Clamp;
        sandRenderer.sharedMaterial.mainTexture = sandTexture;

        sandMesh.vertices = sandVertices;
        sandMesh.uv = sandUvs;
        sandMesh.triangles = sandTriangles;
        sandMesh.RecalculateNormals();

        waterSurface = new GameObject("WaterSurface");
        waterSurface.transform.SetParent(sceneRoot.transform, false);
        var waterFilter = waterSurface.AddComponent<MeshFilter>();
        waterRenderer = waterSurface.AddComponent<MeshRenderer>();
        waterMesh = new Mesh();
        waterMesh.name = "WaterSurfaceMesh";
        waterMesh.MarkDynamic();
        waterFilter.sharedMesh = waterMesh;
        waterRenderer.sharedMaterial = CreateWaterMaterial(new Color(0.35f, 0.62f, 0.88f, 0.56f));
        waterRenderer.enabled = false;
    }

    private void CreateCoreFlag()
    {
        coreFlagRoot = new GameObject("CoreFlag");
        coreFlagRoot.transform.SetParent(sceneRoot.transform, false);

        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(coreFlagRoot.transform, false);
        pole.transform.localScale = new Vector3(0.06f, 0.7f, 0.06f);
        pole.transform.localPosition = new Vector3(0f, 0.7f, 0f);
        Paint(pole, new Color(0.53f, 0.39f, 0.24f));

        var flag = GameObject.CreatePrimitive(PrimitiveType.Cube);
        flag.name = "Flag";
        flag.transform.SetParent(coreFlagRoot.transform, false);
        flag.transform.localScale = new Vector3(0.55f, 0.26f, 0.04f);
        flag.transform.localPosition = new Vector3(0.3f, 1.15f, 0f);
        Paint(flag, new Color(0.9f, 0.27f, 0.27f));
    }

    private void CreatePreview()
    {
        var prefab = LoadBucketPreviewPrefab();
        preview = prefab != null
            ? Instantiate(prefab, sceneRoot.transform, false)
            : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        preview.name = "BucketPreview";
        preview.transform.SetParent(sceneRoot.transform, false);
        preview.transform.localScale = Vector3.one;
        if (prefab == null)
        {
            preview.transform.localScale = new Vector3(BucketVisualRadius * 2f, BucketVisualHeight * 0.5f, BucketVisualRadius * 2f);
            Paint(preview, new Color(0.15f, 0.55f, 0.94f));
        }

        ClearPreviewColliders();

        previewFill = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        previewFill.name = "BucketSandFill";
        previewFill.transform.SetParent(preview.transform, false);
        Destroy(previewFill.GetComponent<Collider>());
        Paint(previewFill, new Color(0.88f, 0.76f, 0.52f));
    }

    private GameObject LoadBucketPreviewPrefab()
    {
        var prefab = Resources.Load<GameObject>("AIStudio/PlasticBucket");
        if (prefab != null)
        {
            return prefab;
        }

        #if UNITY_EDITOR
        return AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AIStudio/Art/Props/PlasticBucket/PlasticBucket.prefab");
        #else
        return null;
        #endif
    }

    private void ClearPreviewColliders()
    {
        if (preview == null)
        {
            return;
        }

        foreach (var collider in preview.GetComponentsInChildren<Collider>(true))
        {
            Destroy(collider);
        }
    }

    private void CreateCamera()
    {
        var cameraObject = new GameObject("Main Camera");
        cameraObject.transform.SetParent(sceneRoot.transform, false);
        gameCamera = cameraObject.AddComponent<Camera>();
        gameCamera.tag = "MainCamera";
        gameCamera.clearFlags = CameraClearFlags.SolidColor;
        gameCamera.backgroundColor = new Color(0.69f, 0.84f, 0.92f);
        gameCamera.allowHDR = false;
        gameCamera.allowMSAA = false;
        gameCamera.nearClipPlane = 0.03f;
        gameCamera.farClipPlane = 300f;
        UpdateCameraTransform();
    }

    private void CreateLight()
    {
        var lightObject = new GameObject("Directional Light");
        lightObject.transform.SetParent(sceneRoot.transform, false);
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.97f, 0.92f);
        light.intensity = 1.18f;
        lightObject.transform.rotation = Quaternion.Euler(52f, -28f, 0f);
    }

    private void StartNewSession()
    {
        AllocateSimIfNeeded();
        collapseVisitId = 0;

        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = (byte)CellType.Empty;
            movedStep[i] = 0;
        }

        for (var i = 0; i < waterAmount.Length; i++)
        {
            waterAmount[i] = 0f;
            waterDelta[i] = 0f;
            sourceWaterLevel[i] = 0f;
        }

        SeedBeach();
        SeedSeaBand();
        SeedStarterMound();

        waveTimeRemaining = 0f;
        simulationAccumulator = 0f;
        bucketFill = 0;
        bucketPackType = CellType.FirmSand;
        System.Array.Clear(bucketPayloadHeights, 0, bucketPayloadHeights.Length);
        sandVisualDirty = true;
        waterVisualDirty = true;
    }

    private void AllocateSimIfNeeded()
    {
        var cellCount = GridSizeX * GridSizeY * GridSizeZ;
        var columnCount = GridSizeX * GridSizeZ;
        if (cells == null || cells.Length != cellCount)
        {
            cells = new byte[cellCount];
            movedStep = new int[cellCount];
            collapseVisit = new int[cellCount];
        }

        if (waterAmount == null || waterAmount.Length != columnCount)
        {
            waterAmount = new float[columnCount];
            waterDelta = new float[columnCount];
            sourceWaterLevel = new float[columnCount];
            sandDetailA = new float[columnCount];
            sandDetailB = new float[columnCount];
            BuildDetailCache();
        }
    }

    private void BuildDetailCache()
    {
        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                var index = ColumnIndex(x, z);
                sandDetailA[index] = Hash01(x * 73856093 ^ z * 19349663 ^ 0x2d);
                sandDetailB[index] = Hash01(x * 83492791 ^ z * 297121507 ^ 0x65);
            }
        }
    }

    private void SeedBeach()
    {
        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                var x01 = x / (float)(GridSizeX - 1);
                var z01 = z / (float)(GridSizeZ - 1);
                var shoreFalloff = 1f - Mathf.InverseLerp(0.58f, 1f, z01);
                var dune = Mathf.Exp(-Mathf.Pow((x01 - 0.5f) * 2.2f, 2f)) * 2.1f;
                var rim = Mathf.Exp(-Mathf.Pow((z01 - 0.22f) * 4f, 2f)) * 1.4f;
                var baseHeight = 2.6f + shoreFalloff * 3.5f + dune + rim;
                var cellsHigh = Mathf.Clamp(Mathf.RoundToInt(baseHeight), 1, GridSizeY - 4);

                for (var y = 0; y < cellsHigh; y++)
                {
                    var type = CellType.LooseSand;
                    if (y == 0)
                    {
                        type = CellType.Rock;
                    }
                    else if (y < 2)
                    {
                        type = CellType.DenseSand;
                    }
                    else if (y < 4)
                    {
                        type = CellType.FirmSand;
                    }
                    else if (y < 6)
                    {
                        type = CellType.SettledSand;
                    }

                    SetCell(x, y, z, type);
                }
            }
        }
    }

    private void SeedSeaBand()
    {
        for (var z = GridSizeZ - 4; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                SetSourceWaterLevel(x, z, 2.4f + (z - (GridSizeZ - 4)) * 0.16f);
            }
        }
    }

    private void SeedStarterMound()
    {
        var centerX = Mathf.RoundToInt((GridSizeX - 1) * CoreNormalizedX);
        var centerZ = Mathf.RoundToInt((GridSizeZ - 1) * CoreNormalizedZ);
        for (var z = centerZ - 3; z <= centerZ + 3; z++)
        {
            for (var x = centerX - 4; x <= centerX + 4; x++)
            {
                if (!InBoundsXZ(x, z))
                {
                    continue;
                }

                var distance = Vector2.Distance(new Vector2(x, z), new Vector2(centerX, centerZ));
                var extra = Mathf.Clamp(4 - Mathf.FloorToInt(distance), 0, 4);
                for (var i = 0; i < extra; i++)
                {
                    AddSandAt(x, z, 1, true);
                }

                PackAt(x, z, 2);
            }
        }
    }

    private void HandleToolHotkeys()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            activeTool = ToolKind.AddSand;
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            activeTool = ToolKind.DigSand;
        }
        else if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            activeTool = ToolKind.CompressSand;
        }
        else if (Input.GetKeyDown(KeyCode.Alpha4))
        {
            activeTool = ToolKind.AddWater;
        }
    }

    private void HandleCamera()
    {
        var dt = Time.deltaTime;
        var yawRadians = cameraYaw * Mathf.Deg2Rad;
        var forward = new Vector3(Mathf.Sin(yawRadians), 0f, Mathf.Cos(yawRadians));
        var right = new Vector3(forward.z, 0f, -forward.x);

        var move = Vector3.zero;
        if (Input.GetKey(KeyCode.W))
        {
            move += forward;
        }
        if (Input.GetKey(KeyCode.S))
        {
            move -= forward;
        }
        if (Input.GetKey(KeyCode.D))
        {
            move += right;
        }
        if (Input.GetKey(KeyCode.A))
        {
            move -= right;
        }

        if (move.sqrMagnitude > 0f)
        {
            cameraFocus += move.normalized * CameraPanSpeed * dt;
        }

        if (Input.GetMouseButton(1))
        {
            var delta = Input.mousePosition - lastMousePosition;
            cameraYaw += delta.x * CameraRotateSpeed;
            cameraPitch = Mathf.Clamp(cameraPitch - delta.y * CameraPitchSpeed, MinCameraPitch, MaxCameraPitch);
        }

        if (Input.GetMouseButton(2))
        {
            var delta = Input.mousePosition - lastMousePosition;
            cameraFocus -= right * delta.x * CameraDragMoveSpeed;
            cameraFocus -= forward * delta.y * CameraDragMoveSpeed;
        }

        if (Input.GetKey(KeyCode.Q))
        {
            cameraYaw -= 44f * dt;
        }
        if (Input.GetKey(KeyCode.E))
        {
            cameraYaw += 44f * dt;
        }

        cameraDistance = Mathf.Clamp(cameraDistance - Input.mouseScrollDelta.y * 1.05f, MinCameraDistance, MaxCameraDistance);
        lastMousePosition = Input.mousePosition;
        UpdateCameraTransform();
    }

    private void UpdateCameraTransform()
    {
        if (gameCamera == null)
        {
            return;
        }

        var rotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        var offset = rotation * new Vector3(0f, 0f, -cameraDistance);
        gameCamera.transform.position = cameraFocus + offset;
        gameCamera.transform.rotation = rotation;
    }

    private void UpdateHover()
    {
        hasHover = false;
        if (gameCamera == null)
        {
            return;
        }

        var ray = gameCamera.ScreenPointToRay(Input.mousePosition);
        // ponytail: brush only needs x/z, so a flat plane is enough and saves mesh-collider rebuilds.
        var groundPlane = new Plane(Vector3.up, Vector3.zero);
        if (!groundPlane.Raycast(ray, out var distance))
        {
            return;
        }

        hoverWorldPoint = ray.GetPoint(distance);
        if (!WorldToColumn(hoverWorldPoint, out hoverX, out hoverZ))
        {
            return;
        }

        hasHover = true;
    }

    private void HandleToolInput()
    {
        if (!hasHover || !Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2))
        {
            return;
        }

        if (brushApplyCooldown > 0f)
        {
            return;
        }

        var changed = ApplyToolAt(hoverX, hoverZ);
        if (!changed)
        {
            return;
        }

        if (activeTool == ToolKind.CompressSand)
        {
            brushApplyCooldown = BrushApplyCooldownMax;
            return;
        }

        if (activeTool == ToolKind.AddWater)
        {
            waterVisualDirty = true;
        }
        else
        {
            sandVisualDirty = true;
            waterVisualDirty = true;
        }

        brushApplyCooldown = BrushApplyCooldownMax;
    }

    private bool ApplyToolAt(int x, int z)
    {
        switch (activeTool)
        {
            case ToolKind.AddSand:
                return PlaceBucketAt(x, z);
            case ToolKind.DigSand:
                return ScoopBucketAt(x, z);
            case ToolKind.CompressSand:
                CycleBucketPackLevel();
                return true;
            case ToolKind.AddWater:
                AddWaterAt(x, z, 2);
                return true;
            default:
                return false;
        }
    }

    private void AddSandAt(int x, int z, int amount, bool packed)
    {
        if (!InBoundsXZ(x, z))
        {
            return;
        }

        for (var i = 0; i < amount; i++)
        {
            var top = TopOccupiedY(x, z);
            var targetY = Mathf.Clamp(top + 1, 0, GridSizeY - 1);
            while (targetY < GridSizeY && GetCell(x, targetY, z) != CellType.Empty)
            {
                targetY++;
            }

            if (targetY >= GridSizeY)
            {
                break;
            }

            SetCell(x, targetY, z, packed ? CellType.FirmSand : CellType.LooseSand);
        }
    }

    private void DigAt(int x, int z, int amount)
    {
        for (var i = 0; i < amount; i++)
        {
            var top = TopOccupiedY(x, z);
            if (top < 0)
            {
                return;
            }

            SetCell(x, top, z, CellType.Empty);
        }
    }

    private bool ScoopBucketAt(int centerX, int centerZ)
    {
        if (bucketFill > 0)
        {
            return false;
        }

        System.Array.Clear(bucketPayloadHeights, 0, bucketPayloadHeights.Length);
        var removed = 0;
        var totalLevel = 0f;

        for (var localZ = 0; localZ < BucketSpan; localZ++)
        {
            for (var localX = 0; localX < BucketSpan; localX++)
            {
                var x = centerX + localX - BucketHalfSpan;
                var z = centerZ + localZ - BucketHalfSpan;
                if (!InBoundsXZ(x, z))
                {
                    continue;
                }

                var index = BucketStampIndex(localX, localZ);
                var targetHeight = BucketStampHeights[index];
                for (var i = 0; i < targetHeight; i++)
                {
                    var top = TopSandY(x, z);
                    if (top < 0)
                    {
                        break;
                    }

                    var type = GetCell(x, top, z);
                    if (!IsSand(type) || type == CellType.Rock)
                    {
                        break;
                    }

                    SetCell(x, top, z, CellType.Empty);
                    bucketPayloadHeights[index]++;
                    removed++;
                    totalLevel += SandCompactionLevel(type);
                }
            }
        }

        if (removed <= 0)
        {
            return false;
        }

        bucketFill = removed;
        var averageLevel = Mathf.RoundToInt(totalLevel / removed);
        bucketPackType = PackTypeFromLevel(averageLevel);
        return true;
    }

    private bool PlaceBucketAt(int centerX, int centerZ)
    {
        if (bucketFill <= 0)
        {
            return false;
        }

        if (!TryGetBucketPlacementBaseY(centerX, centerZ, out var baseY))
        {
            return false;
        }

        var payloadHeight = BucketPayloadMaxHeight();
        if (payloadHeight <= 0 || !CanPlaceExactBucketAt(centerX, centerZ, baseY, payloadHeight))
        {
            return false;
        }

        var placed = 0;
        for (var layer = 0; layer < payloadHeight; layer++)
        {
            for (var localZ = 0; localZ < BucketSpan; localZ++)
            {
                for (var localX = 0; localX < BucketSpan; localX++)
                {
                    var index = BucketStampIndex(localX, localZ);
                    if (bucketPayloadHeights[index] <= layer)
                    {
                        continue;
                    }

                    var x = centerX + localX - BucketHalfSpan;
                    var z = centerZ + localZ - BucketHalfSpan;
                    var targetY = baseY + layer;
                    SetCell(x, targetY, z, CellType.MoldedSand);
                    placed++;
                }
            }
        }

        bucketFill = 0;
        System.Array.Clear(bucketPayloadHeights, 0, bucketPayloadHeights.Length);

        return placed > 0;
    }

    private bool TryGetBucketPlacementBaseY(int centerX, int centerZ, out int baseY)
    {
        baseY = -1;
        var foundSupport = false;

        for (var localZ = 0; localZ < BucketSpan; localZ++)
        {
            for (var localX = 0; localX < BucketSpan; localX++)
            {
                var index = BucketStampIndex(localX, localZ);
                if (bucketPayloadHeights[index] <= 0)
                {
                    continue;
                }

                var x = centerX + localX - BucketHalfSpan;
                var z = centerZ + localZ - BucketHalfSpan;
                if (!InBoundsXZ(x, z))
                {
                    continue;
                }

                foundSupport = true;
                baseY = Mathf.Max(baseY, TopOccupiedY(x, z) + 1);
            }
        }

        return foundSupport && baseY >= 0 && baseY < GridSizeY;
    }

    private bool CanPlaceExactBucketAt(int centerX, int centerZ, int baseY, int maxHeight)
    {
        for (var layer = 0; layer < maxHeight; layer++)
        {
            for (var localZ = 0; localZ < BucketSpan; localZ++)
            {
                for (var localX = 0; localX < BucketSpan; localX++)
                {
                    var index = BucketStampIndex(localX, localZ);
                    if (bucketPayloadHeights[index] <= layer)
                    {
                        continue;
                    }

                    var x = centerX + localX - BucketHalfSpan;
                    var z = centerZ + localZ - BucketHalfSpan;
                    var targetY = baseY + layer;
                    if (!InBounds(x, targetY, z) || GetCell(x, targetY, z) != CellType.Empty)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private void PackAt(int x, int z, int depth)
    {
        var packed = 0;
        for (var y = GridSizeY - 1; y >= 0 && packed < depth; y--)
        {
            var type = GetCell(x, y, z);
            if (!IsSand(type) || type == CellType.Rock)
            {
                continue;
            }

            SetCell(x, y, z, PromoteSand(type));
            packed++;
        }
    }

    private void CycleBucketPackLevel()
    {
        bucketPackType = bucketPackType == CellType.Rock ? CellType.LooseSand : PromoteSand(bucketPackType);
    }

    private void AddWaterAt(int x, int z, int amount)
    {
        if (!InBoundsXZ(x, z))
        {
            return;
        }

        AddWaterColumn(x, z, amount * 0.7f);
    }

    private void StepSandSimulation(float dt)
    {
        var waterChanged = StepWaveInjection(dt);
        for (var pass = 0; pass < WaterPassesPerStep; pass++)
        {
            waterChanged |= RefillWaterSources();
            StepWaterPass();
            waterChanged |= ApplyWaterDelta();
        }

        var sandChanged = TryErodeMoldedSand();
        sandChanged |= TryErodeSand();
        sandChanged |= StepSandDots();
        simulationFlip = !simulationFlip;

        if (waterChanged || sandChanged)
        {
            waterVisualDirty = true;
        }

        if (sandChanged)
        {
            sandVisualDirty = true;
        }
    }

    private bool StepWaveInjection(float dt)
    {
        if (waveTimeRemaining <= 0f)
        {
            return false;
        }

        waveTimeRemaining = Mathf.Max(0f, waveTimeRemaining - dt);
        var progress = 1f - waveTimeRemaining / WaveDuration;
        var frontZ = Mathf.RoundToInt(Mathf.Lerp(GridSizeZ - 2, GridSizeZ * 0.36f, progress));
        var waveFill = 0.26f + Mathf.Sin(progress * Mathf.PI) * 0.42f;
        var changed = false;

        for (var z = frontZ; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                if (((x + z + Mathf.RoundToInt(progress * 9f)) & 1) == 0 || z >= GridSizeZ - 2)
                {
                    changed |= AddWaterColumn(x, z, waveFill);
                }
            }
        }

        return changed;
    }

    private bool RefillWaterSources()
    {
        var changed = false;
        for (var i = 0; i < sourceWaterLevel.Length; i++)
        {
            if (waterAmount[i] < sourceWaterLevel[i])
            {
                var next = Mathf.Min(sourceWaterLevel[i], waterAmount[i] + 0.18f);
                if (Mathf.Abs(next - waterAmount[i]) > 0.0001f)
                {
                    waterAmount[i] = next;
                    changed = true;
                }
            }
        }

        return changed;
    }

    private void StepWaterPass()
    {
        System.Array.Clear(waterDelta, 0, waterDelta.Length);

        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                var index = ColumnIndex(x, z);
                var amount = waterAmount[index];
                if (amount <= 0.02f)
                {
                    continue;
                }

                if (!FindLowestFlowNeighbor(x, z, out var nx, out var nz, out var neighborHeight))
                {
                    if (sourceWaterLevel[index] <= 0f && TopSandY(x, z) >= 0)
                    {
                        waterDelta[index] -= Mathf.Min(amount, 0.02f);
                    }

                    continue;
                }

                var currentHeight = CombinedHeight(x, z);
                var slope = currentHeight - neighborHeight;
                if (slope <= 0.01f)
                {
                    continue;
                }

                var move = Mathf.Min(amount, Mathf.Clamp(slope / CellHeight * 0.18f, 0.04f, 0.7f));
                waterDelta[index] -= move;
                waterDelta[ColumnIndex(nx, nz)] += move;
            }
        }
    }

    private bool TryErodeSand()
    {
        var changed = false;
        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                var water = waterAmount[ColumnIndex(x, z)];
                if (water < 0.18f)
                {
                    continue;
                }

                var top = TopSandY(x, z);
                if (top <= 0)
                {
                    continue;
                }

                var topType = GetCell(x, top, z);
                if (!IsMovableSand(topType))
                {
                    continue;
                }

                if (!FindLowestFlowNeighbor(x, z, out var nx, out var nz, out var neighborHeight))
                {
                    continue;
                }

                var slope = CombinedHeight(x, z) - neighborHeight;
                if (slope < 0.08f || Random.value > ErosionChance(topType, water, slope))
                {
                    continue;
                }

                var targetTop = TopSandY(nx, nz);
                var targetY = Mathf.Clamp(targetTop + 1, 0, GridSizeY - 1);
                if (GetCell(nx, targetY, nz) != CellType.Empty)
                {
                    continue;
                }

                SetCell(x, top, z, CellType.Empty);
                SetCell(nx, targetY, nz, DemoteSand(topType));
                AddWaterColumn(nx, nz, 0.04f);
                changed = true;
            }
        }

        return changed;
    }

    private bool TryErodeMoldedSand()
    {
        var changed = false;
        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                var water = waterAmount[ColumnIndex(x, z)];
                if (water < 0.22f)
                {
                    continue;
                }

                if (!TryGetMoldedColumnRange(x, z, out var bottomY, out var topY))
                {
                    continue;
                }

                if (!FindLowestFlowNeighbor(x, z, out var nx, out var nz, out var neighborHeight))
                {
                    continue;
                }

                var slope = CombinedHeight(x, z) - neighborHeight;
                if (slope < 0.05f)
                {
                    continue;
                }

                var exposedSides = CountMoldedExposedSides(x, z, bottomY);
                if (exposedSides <= 0)
                {
                    continue;
                }

                var breakChance = Mathf.Clamp01(0.04f + water * 0.11f + slope * 0.22f + exposedSides * 0.1f);
                if (Random.value > breakChance)
                {
                    continue;
                }

                changed |= UndercutSupportColumn(nx, nz, bottomY);
                changed |= ReleaseMoldedColumn(x, z, bottomY, topY, water);
                changed |= TryCollapseMoldedClusterAround(x, z, water);
            }
        }

        return changed;
    }

    private bool ApplyWaterDelta()
    {
        var changed = false;
        for (var i = 0; i < waterAmount.Length; i++)
        {
            if (Mathf.Abs(waterDelta[i]) < 0.0001f)
            {
                continue;
            }

            var next = Mathf.Max(0f, waterAmount[i] + waterDelta[i]);
            if (Mathf.Abs(next - waterAmount[i]) > 0.0001f)
            {
                waterAmount[i] = next;
                changed = true;
            }
        }

        return changed;
    }

    private bool StepSandDots()
    {
        var stepId = ++simulationStepId;
        var changed = false;
        for (var y = 1; y < GridSizeY; y++)
        {
            if (simulationFlip)
            {
                for (var z = GridSizeZ - 1; z >= 0; z--)
                {
                    for (var x = GridSizeX - 1; x >= 0; x--)
                    {
                        changed |= TryMoveSand(x, y, z, stepId);
                    }
                }
            }
            else
            {
                for (var z = 0; z < GridSizeZ; z++)
                {
                    for (var x = 0; x < GridSizeX; x++)
                    {
                        changed |= TryMoveSand(x, y, z, stepId);
                    }
                }
            }
        }

        return changed;
    }

    private bool TryMoveSand(int x, int y, int z, int stepId)
    {
        var index = CellIndex(x, y, z);
        if (movedStep[index] == stepId)
        {
            return false;
        }

        var type = GetCell(x, y, z);
        if (!IsMovableSand(type))
        {
            return false;
        }

        if (GetCell(x, y - 1, z) == CellType.Empty)
        {
            MoveCell(index, CellIndex(x, y - 1, z));
            movedStep[CellIndex(x, y - 1, z)] = stepId;
            movedStep[index] = stepId;
            return true;
        }

        if (Random.value > DiagonalSlideChance(type, WaterInfluenceAt(x, z)))
        {
            return false;
        }

        var phase = (x + z + y + (simulationFlip ? 1 : 0)) & 7;
        for (var i = 0; i < SandDiagDx.Length; i++)
        {
            var dir = (i + phase) & 7;
            var nx = x + SandDiagDx[dir];
            var nz = z + SandDiagDz[dir];
            if (!InBounds(nx, y - 1, nz))
            {
                continue;
            }

            var targetIndex = CellIndex(nx, y - 1, nz);
            if (cells[targetIndex] != (byte)CellType.Empty)
            {
                continue;
            }

            MoveCell(index, targetIndex);
            movedStep[targetIndex] = stepId;
            movedStep[index] = stepId;
            return true;
        }

        return false;
    }

    private bool FindLowestFlowNeighbor(int x, int z, out int bestX, out int bestZ, out float bestHeight)
    {
        bestX = -1;
        bestZ = -1;
        bestHeight = CombinedHeight(x, z);
        var phase = (x + z + (simulationFlip ? 1 : 0)) & 7;
        for (var i = 0; i < WaterLateralDx.Length; i++)
        {
            var dir = (i + phase) & 7;
            var nx = x + WaterLateralDx[dir];
            var nz = z + WaterLateralDz[dir];
            if (!InBoundsXZ(nx, nz))
            {
                continue;
            }

            var neighborHeight = CombinedHeight(nx, nz);
            if (neighborHeight + 0.01f >= bestHeight)
            {
                continue;
            }

            bestHeight = neighborHeight;
            bestX = nx;
            bestZ = nz;
        }

        return bestX >= 0;
    }

    private bool TryGetMoldedColumnRange(int x, int z, out int bottomY, out int topY)
    {
        bottomY = -1;
        topY = -1;
        for (var y = 0; y < GridSizeY; y++)
        {
            if (GetCell(x, y, z) != CellType.MoldedSand)
            {
                continue;
            }

            if (bottomY < 0)
            {
                bottomY = y;
            }

            topY = y;
        }

        return bottomY >= 0;
    }

    private int CountMoldedExposedSides(int x, int z, int bottomY)
    {
        var exposed = 0;
        if (!InBoundsXZ(x + 1, z) || TopOccupiedY(x + 1, z) < bottomY) exposed++;
        if (!InBoundsXZ(x - 1, z) || TopOccupiedY(x - 1, z) < bottomY) exposed++;
        if (!InBoundsXZ(x, z + 1) || TopOccupiedY(x, z + 1) < bottomY) exposed++;
        if (!InBoundsXZ(x, z - 1) || TopOccupiedY(x, z - 1) < bottomY) exposed++;
        return exposed;
    }

    private bool UndercutSupportColumn(int x, int z, int referenceBottomY)
    {
        if (!InBoundsXZ(x, z))
        {
            return false;
        }

        var maxY = Mathf.Clamp(referenceBottomY - 1, 0, GridSizeY - 1);
        for (var y = maxY; y >= 0; y--)
        {
            var type = GetCell(x, y, z);
            if (!IsMovableSand(type))
            {
                continue;
            }

            SetCell(x, y, z, CellType.Empty);
            return true;
        }

        return false;
    }

    private bool ReleaseMoldedColumn(int x, int z, int bottomY, int topY, float water)
    {
        var changed = false;
        for (var y = bottomY; y <= topY; y++)
        {
            if (GetCell(x, y, z) != CellType.MoldedSand)
            {
                continue;
            }

            var nextType = water > 0.55f || y >= topY - 1
                ? CellType.LooseSand
                : CellType.SettledSand;
            SetCell(x, y, z, nextType);
            changed = true;
        }

        return changed;
    }

    private bool TryCollapseMoldedClusterAround(int centerX, int centerZ, float water)
    {
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var x = centerX + dx;
                var z = centerZ + dz;
                if (!InBoundsXZ(x, z) || !TryGetMoldedColumnRange(x, z, out _, out var topY))
                {
                    continue;
                }

                if (TryCollapseMoldedClusterAt(x, topY, z, water))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryCollapseMoldedClusterAt(int startX, int startY, int startZ, float water)
    {
        if (!InBounds(startX, startY, startZ) || GetCell(startX, startY, startZ) != CellType.MoldedSand)
        {
            return false;
        }

        BeginCollapseVisit();
        collapseFrontier.Clear();
        collapseCluster.Clear();
        var startIndex = CellIndex(startX, startY, startZ);
        collapseVisit[startIndex] = collapseVisitId;
        collapseFrontier.Add(startIndex);
        var lowestY = startY;
        var highestY = startY;

        for (var i = 0; i < collapseFrontier.Count; i++)
        {
            var index = collapseFrontier[i];
            collapseCluster.Add(index);
            DecodeCellIndex(index, out var x, out var y, out var z);
            lowestY = Mathf.Min(lowestY, y);
            highestY = Mathf.Max(highestY, y);

            TryAddMoldedNeighbor(x + 1, y, z);
            TryAddMoldedNeighbor(x - 1, y, z);
            TryAddMoldedNeighbor(x, y + 1, z);
            TryAddMoldedNeighbor(x, y - 1, z);
            TryAddMoldedNeighbor(x, y, z + 1);
            TryAddMoldedNeighbor(x, y, z - 1);
        }

        var baseCells = 0;
        var supportedCells = 0;
        for (var i = 0; i < collapseCluster.Count; i++)
        {
            DecodeCellIndex(collapseCluster[i], out var x, out var y, out var z);
            if (y != lowestY)
            {
                continue;
            }

            baseCells++;
            if (y == 0 || GetCell(x, y - 1, z) != CellType.Empty)
            {
                supportedCells++;
            }
        }

        if (baseCells == 0)
        {
            return false;
        }

        var supportRatio = supportedCells / (float)baseCells;
        var collapseThreshold = Mathf.Clamp01(0.78f - water * 0.25f);
        if (supportRatio >= collapseThreshold)
        {
            return false;
        }

        var heightSpan = Mathf.Max(1, highestY - lowestY);
        for (var i = 0; i < collapseCluster.Count; i++)
        {
            DecodeCellIndex(collapseCluster[i], out var x, out var y, out var z);
            var height01 = (y - lowestY) / (float)heightSpan;
            var nextType = height01 > 0.58f ? CellType.LooseSand : CellType.SettledSand;
            SetCell(x, y, z, nextType);
        }

        return true;
    }

    private void BeginCollapseVisit()
    {
        collapseVisitId++;
        if (collapseVisitId != int.MaxValue)
        {
            return;
        }

        System.Array.Clear(collapseVisit, 0, collapseVisit.Length);
        collapseVisitId = 1;
    }

    private void TryAddMoldedNeighbor(int x, int y, int z)
    {
        if (!InBounds(x, y, z) || GetCell(x, y, z) != CellType.MoldedSand)
        {
            return;
        }

        var index = CellIndex(x, y, z);
        if (collapseVisit[index] == collapseVisitId)
        {
            return;
        }

        collapseVisit[index] = collapseVisitId;
        collapseFrontier.Add(index);
    }

    private void DecodeCellIndex(int index, out int x, out int y, out int z)
    {
        x = index % GridSizeX;
        var yz = index / GridSizeX;
        y = yz % GridSizeY;
        z = yz / GridSizeY;
    }

    private float DetailNoiseAt(int x, int z)
    {
        return sandDetailA[ColumnIndex(x, z)];
    }

    private float DetailNoise2At(int x, int z)
    {
        return sandDetailB[ColumnIndex(x, z)];
    }

    private float SampleDetailBilinear(float sampleX, float sampleZ, float[] detail)
    {
        sampleX = Mathf.Clamp(sampleX, 0f, GridSizeX - 1f);
        sampleZ = Mathf.Clamp(sampleZ, 0f, GridSizeZ - 1f);

        var x0 = Mathf.FloorToInt(sampleX);
        var z0 = Mathf.FloorToInt(sampleZ);
        var x1 = Mathf.Min(GridSizeX - 1, x0 + 1);
        var z1 = Mathf.Min(GridSizeZ - 1, z0 + 1);
        var tx = sampleX - x0;
        var tz = sampleZ - z0;

        var a = detail[ColumnIndex(x0, z0)];
        var b = detail[ColumnIndex(x1, z0)];
        var c = detail[ColumnIndex(x0, z1)];
        var d = detail[ColumnIndex(x1, z1)];
        var top = Mathf.Lerp(a, b, tx);
        var bottom = Mathf.Lerp(c, d, tx);
        return Mathf.Lerp(top, bottom, tz);
    }

    private float Hash01(int seed)
    {
        unchecked
        {
            var x = (uint)seed;
            x ^= x >> 16;
            x *= 0x7feb352d;
            x ^= x >> 15;
            x *= 0x846ca68b;
            x ^= x >> 16;
            return (x & 0x00ffffff) / 16777215f;
        }
    }

    private float CombinedHeight(int x, int z)
    {
        return SandSurfaceHeight(x, z) + waterAmount[ColumnIndex(x, z)] * CellHeight;
    }

    private bool AddWaterColumn(int x, int z, float amount)
    {
        if (!InBoundsXZ(x, z) || amount <= 0f)
        {
            return false;
        }

        var index = ColumnIndex(x, z);
        var next = Mathf.Clamp(waterAmount[index] + amount, 0f, 6f);
        if (Mathf.Abs(next - waterAmount[index]) <= 0.0001f)
        {
            return false;
        }

        waterAmount[index] = next;
        return true;
    }

    private void SetSourceWaterLevel(int x, int z, float level)
    {
        if (!InBoundsXZ(x, z))
        {
            return;
        }

        var index = ColumnIndex(x, z);
        sourceWaterLevel[index] = Mathf.Max(sourceWaterLevel[index], level);
        waterAmount[index] = Mathf.Max(waterAmount[index], sourceWaterLevel[index]);
    }

    private float DiagonalSlideChance(CellType type, int waterNeighbors)
    {
        if (type == CellType.MoldedSand)
        {
            return 0f;
        }

        return Mathf.Clamp01(0.86f - SandLevel01(type) * 0.72f + waterNeighbors * 0.06f);
    }

    private float ErosionChance(CellType type, float water, float slope)
    {
        if (type == CellType.Rock || type == CellType.MoldedSand)
        {
            return 0f;
        }

        return Mathf.Clamp01(water * 0.08f + slope * 0.26f - SandLevel01(type) * 0.22f);
    }

    private void SyncSandVisuals()
    {
        var sandChanged = sandVisualDirty;
        if (sandChanged)
        {
            SyncSandSurfaceMesh();
            BuildSandTexture();
            UpdateCoreFlagPosition();
            sandVisualDirty = false;
        }

        if (waterVisualDirty || sandChanged)
        {
            RebuildWaterSurfaceMesh();
            waterVisualDirty = false;
        }
    }

    private void SyncSandSurfaceMesh()
    {
        var vertexIndex = 0;
        for (var z = 0; z <= GridSizeZ; z++)
        {
            for (var x = 0; x <= GridSizeX; x++)
            {
                sandVertices[vertexIndex].y = SampleVertexSandHeight(x, z);
                vertexIndex++;
            }
        }

        sandMesh.vertices = sandVertices;
        sandMesh.RecalculateNormals();
        sandMesh.RecalculateBounds();
    }

    private void BuildSandTexture()
    {
        var pixelIndex = 0;
        for (var z = 0; z < GridSizeZ; z++)
        {
            for (var x = 0; x < GridSizeX; x++)
            {
                sandPixels[pixelIndex++] = SandColorAt(x, z);
            }
        }

        sandTexture.SetPixels(sandPixels);
        sandTexture.Apply(false, false);
    }

    private void RebuildWaterSurfaceMesh()
    {
        var renderX = GridSizeX * WaterRenderScale;
        var renderZ = GridSizeZ * WaterRenderScale;
        if (!HasVisibleWater())
        {
            waterRenderer.enabled = false;
            waterMesh.Clear();
            return;
        }

        waterRenderer.enabled = true;
        EnsureWaterRenderBuffers(renderX, renderZ);

        var vertexIndex = 0;
        for (var z = 0; z <= renderZ; z++)
        {
            for (var x = 0; x <= renderX; x++)
            {
                if (waterMeshLayoutDirty)
                {
                    waterVertices[vertexIndex].x = WaterVertexLocalX(x, renderX);
                    waterVertices[vertexIndex].z = WaterVertexLocalZ(z, renderZ);
                    waterUvs[vertexIndex] = new Vector2((float)x / renderX, (float)z / renderZ);
                }

                waterVertices[vertexIndex].y = SampleVertexWaterHeight(x, z, renderX, renderZ);
                vertexIndex++;
            }
        }

        if (waterMeshLayoutDirty)
        {
            var triangleIndex = 0;
            for (var z = 0; z < renderZ; z++)
            {
                for (var x = 0; x < renderX; x++)
                {
                    var a = x + (renderX + 1) * z;
                    var b = a + 1;
                    var c = a + renderX + 1;
                    var d = c + 1;

                    waterTriangles[triangleIndex + 0] = a;
                    waterTriangles[triangleIndex + 1] = c;
                    waterTriangles[triangleIndex + 2] = b;
                    waterTriangles[triangleIndex + 3] = b;
                    waterTriangles[triangleIndex + 4] = c;
                    waterTriangles[triangleIndex + 5] = d;

                    triangleIndex += 6;
                }
            }
        }

        var pixelIndex = 0;
        for (var z = 0; z < renderZ; z++)
        {
            for (var x = 0; x < renderX; x++)
            {
                waterPixels[pixelIndex++] = SampleWaterColor(x, z, renderX, renderZ);
            }
        }

        if (waterMeshLayoutDirty)
        {
            waterMesh.Clear();
            waterMesh.vertices = waterVertices;
            waterMesh.uv = waterUvs;
            waterMesh.triangles = waterTriangles;
        }
        else
        {
            waterMesh.vertices = waterVertices;
        }

        if (waterNeedsNormals)
        {
            waterMesh.RecalculateNormals();
        }
        else
        {
            waterMesh.RecalculateBounds();
        }

        waterTexture.SetPixels(waterPixels);
        waterTexture.Apply(false, false);

        waterMeshLayoutDirty = false;
    }

    private void EnsureWaterRenderBuffers(int renderX, int renderZ)
    {
        var vertexCount = (renderX + 1) * (renderZ + 1);
        var triangleCount = renderX * renderZ * 6;
        if (waterTexture != null &&
            waterTexture.width == renderX &&
            waterTexture.height == renderZ &&
            waterPixels != null &&
            waterPixels.Length == renderX * renderZ &&
            waterVertices != null &&
            waterVertices.Length == vertexCount &&
            waterUvs != null &&
            waterUvs.Length == vertexCount &&
            waterTriangles != null &&
            waterTriangles.Length == triangleCount)
        {
            return;
        }

        waterTexture = new Texture2D(renderX, renderZ, TextureFormat.RGBA32, false);
        waterTexture.filterMode = FilterMode.Bilinear;
        waterTexture.wrapMode = TextureWrapMode.Clamp;
        waterPixels = new Color[renderX * renderZ];
        waterVertices = new Vector3[vertexCount];
        waterUvs = new Vector2[vertexCount];
        waterTriangles = new int[triangleCount];
        if (waterRenderer != null && waterRenderer.sharedMaterial != null)
        {
            waterRenderer.sharedMaterial.mainTexture = waterTexture;
        }

        waterMeshLayoutDirty = true;
    }

    private bool HasVisibleWater()
    {
        for (var i = 0; i < waterAmount.Length; i++)
        {
            if (waterAmount[i] > 0.03f)
            {
                return true;
            }
        }

        return false;
    }

    private float SampleVertexWaterHeight(int vertexX, int vertexZ, int renderX, int renderZ)
    {
        var sampleX = vertexX / (float)WaterRenderScale;
        var sampleZ = vertexZ / (float)WaterRenderScale;
        return SampleSmoothedWaterHeight(sampleX, sampleZ);
    }

    private float SampleVertexSandHeight(int vertexX, int vertexZ)
    {
        float sum = 0f;
        float maxHeight = 0f;
        var count = 0;
        var hardEdge = false;
        for (var dz = -1; dz <= 0; dz++)
        {
            for (var dx = -1; dx <= 0; dx++)
            {
                var x = vertexX + dx;
                var z = vertexZ + dz;
                if (!InBoundsXZ(x, z))
                {
                    continue;
                }

                var height = SandSurfaceHeight(x, z);
                sum += height;
                maxHeight = Mathf.Max(maxHeight, height);
                var top = TopSandY(x, z);
                if (top >= 0 && GetCell(x, top, z) == CellType.MoldedSand)
                {
                    hardEdge = true;
                }

                count++;
            }
        }

        if (count == 0)
        {
            return 0f;
        }

        if (hardEdge)
        {
            return maxHeight;
        }

        return sum / count;
    }

    private float SampleSmoothedWaterHeight(float sampleX, float sampleZ)
    {
        var baseWater = SampleWaterAmountBilinear(sampleX, sampleZ);
        var blurWater =
            SampleWaterAmountBilinear(sampleX - 0.35f, sampleZ) +
            SampleWaterAmountBilinear(sampleX + 0.35f, sampleZ) +
            SampleWaterAmountBilinear(sampleX, sampleZ - 0.35f) +
            SampleWaterAmountBilinear(sampleX, sampleZ + 0.35f);
        var amount = Mathf.Lerp(baseWater, blurWater * 0.25f, 0.7f);
        var sandHeight = SampleSandHeightBilinear(sampleX, sampleZ);
        if (amount <= 0.02f)
        {
            return sandHeight + 0.01f;
        }

        var ripple = Mathf.Sin(sampleX * 0.9f + sampleZ * 1.2f) * 0.012f;
        ripple += Mathf.Sin(sampleX * 1.7f - sampleZ * 1.1f) * 0.006f;
        ripple *= Mathf.Clamp01(amount * 1.6f);
        return sandHeight + amount * CellHeight + 0.02f + ripple;
    }

    private float SampleWaterAmountBilinear(float sampleX, float sampleZ)
    {
        sampleX = Mathf.Clamp(sampleX, 0f, GridSizeX - 1f);
        sampleZ = Mathf.Clamp(sampleZ, 0f, GridSizeZ - 1f);

        var x0 = Mathf.FloorToInt(sampleX);
        var z0 = Mathf.FloorToInt(sampleZ);
        var x1 = Mathf.Min(GridSizeX - 1, x0 + 1);
        var z1 = Mathf.Min(GridSizeZ - 1, z0 + 1);
        var tx = sampleX - x0;
        var tz = sampleZ - z0;

        var a = waterAmount[ColumnIndex(x0, z0)];
        var b = waterAmount[ColumnIndex(x1, z0)];
        var c = waterAmount[ColumnIndex(x0, z1)];
        var d = waterAmount[ColumnIndex(x1, z1)];
        var top = Mathf.Lerp(a, b, tx);
        var bottom = Mathf.Lerp(c, d, tx);
        return Mathf.Lerp(top, bottom, tz);
    }

    private float SampleSandHeightBilinear(float sampleX, float sampleZ)
    {
        sampleX = Mathf.Clamp(sampleX, 0f, GridSizeX - 1f);
        sampleZ = Mathf.Clamp(sampleZ, 0f, GridSizeZ - 1f);

        var x0 = Mathf.FloorToInt(sampleX);
        var z0 = Mathf.FloorToInt(sampleZ);
        var x1 = Mathf.Min(GridSizeX - 1, x0 + 1);
        var z1 = Mathf.Min(GridSizeZ - 1, z0 + 1);
        var tx = sampleX - x0;
        var tz = sampleZ - z0;

        var a = SandSurfaceHeight(x0, z0);
        var b = SandSurfaceHeight(x1, z0);
        var c = SandSurfaceHeight(x0, z1);
        var d = SandSurfaceHeight(x1, z1);
        var top = Mathf.Lerp(a, b, tx);
        var bottom = Mathf.Lerp(c, d, tx);
        return Mathf.Lerp(top, bottom, tz);
    }

    private Color SampleWaterColor(int pixelX, int pixelZ, int renderX, int renderZ)
    {
        var sampleX = (pixelX + 0.5f) / WaterRenderScale;
        var sampleZ = (pixelZ + 0.5f) / WaterRenderScale;
        var amount = SampleWaterAmountBilinear(sampleX, sampleZ);
        var edgeBlur =
            SampleWaterAmountBilinear(sampleX - 0.4f, sampleZ) +
            SampleWaterAmountBilinear(sampleX + 0.4f, sampleZ) +
            SampleWaterAmountBilinear(sampleX, sampleZ - 0.4f) +
            SampleWaterAmountBilinear(sampleX, sampleZ + 0.4f);
        amount = Mathf.Lerp(amount, edgeBlur * 0.25f, 0.7f);
        var alpha = Mathf.Clamp01((amount - 0.012f) * 2.2f) * 0.62f;
        var foam = Mathf.Clamp01((amount - 0.035f) * 1.6f);
        var shimmer = Mathf.Clamp01(0.5f + Mathf.Sin(sampleX * 1.1f + sampleZ * 1.3f) * 0.5f);
        var detail = SampleDetailBilinear(sampleX, sampleZ, sandDetailA);
        var detail2 = SampleDetailBilinear(sampleX * 0.72f + 0.37f, sampleZ * 0.72f + 0.11f, sandDetailB);
        var shallow = new Color(0.8f, 0.94f, 1f, alpha * 0.72f);
        var mid = new Color(0.34f, 0.67f, 0.92f, alpha * 0.9f);
        var deep = new Color(0.14f, 0.42f, 0.74f, alpha);
        var color = Color.Lerp(shallow, mid, Mathf.Clamp01(amount * 1.1f));
        color = Color.Lerp(color, deep, foam * 0.85f);
        var sparkle = Mathf.Clamp01((detail - 0.68f) * 2.8f + shimmer * 0.45f);
        var foamLine = Mathf.Clamp01((detail2 - 0.56f) * 1.9f + foam * 0.7f);
        color = Color.Lerp(color, new Color(0.92f, 0.98f, 1f, color.a), sparkle * 0.11f);
        color = Color.Lerp(color, new Color(0.86f, 0.97f, 1f, color.a), foamLine * 0.08f);
        return color;
    }

    private float SandSurfaceHeight(int x, int z)
    {
        var top = TopSandY(x, z);
        return top >= 0 ? (top + 1) * CellHeight : 0f;
    }

    private float WaterSurfaceHeight(int x, int z)
    {
        return SandSurfaceHeight(x, z) + waterAmount[ColumnIndex(x, z)] * CellHeight + 0.02f;
    }

    private Color SandColorAt(int x, int z)
    {
        var top = TopSandY(x, z);
        if (top < 0)
        {
            return new Color(0.92f, 0.8f, 0.58f);
        }

        var topType = GetCell(x, top, z);
        var compaction = ColumnCompaction01(x, z);
        var waterDepth = WaterDepthAt(x, z);
        var detail = DetailNoiseAt(x, z);
        var detail2 = DetailNoise2At(x, z);
        var baseColor = new Color(0.9f, 0.77f, 0.52f);
        var carvedColor = new Color(0.73f, 0.62f, 0.45f);
        var denseColor = new Color(0.62f, 0.51f, 0.37f);
        var rockColor = new Color(0.47f, 0.47f, 0.49f);

        var color = Color.Lerp(baseColor, carvedColor, Mathf.Clamp01(waterDepth * 0.12f));
        color = Color.Lerp(color, denseColor, compaction * 0.65f);
        if (topType == CellType.Rock)
        {
            color = Color.Lerp(color, rockColor, 0.9f);
        }
        else if (topType == CellType.MoldedSand)
        {
            color = Color.Lerp(color, denseColor, 0.82f);
        }

        if (waterDepth > 0)
        {
            color = Color.Lerp(color, new Color(0.33f, 0.53f, 0.73f), Mathf.Clamp01(0.1f + waterDepth * 0.03f));
        }

        var contour = 1f - Mathf.Abs(Mathf.Repeat((top + 1) * 0.37f + detail2 * 0.7f, 1f) - 0.5f) * 2f;
        var grain = Mathf.Lerp(0.93f, 1.07f, detail);
        color *= grain;
        color = Color.Lerp(color, color * 0.84f, contour * (0.08f + compaction * 0.05f));
        var speckle = Mathf.Clamp01((detail2 - 0.8f) * 4.5f);
        color = Color.Lerp(color, new Color(0.97f, 0.87f, 0.63f), speckle * 0.07f);
        return color;
    }

    private void UpdateCoreFlagPosition()
    {
        if (coreFlagRoot == null)
        {
            return;
        }

        var x = Mathf.RoundToInt((GridSizeX - 1) * CoreNormalizedX);
        var z = Mathf.RoundToInt((GridSizeZ - 1) * CoreNormalizedZ);
        coreFlagRoot.transform.localPosition = new Vector3(GridLocalX(x), SandSurfaceHeight(x, z), GridLocalZ(z));
    }

    private void UpdatePreview()
    {
        if (preview == null)
        {
            return;
        }

        var showBucket = hasHover && (activeTool == ToolKind.AddSand || activeTool == ToolKind.DigSand);
        preview.SetActive(showBucket);
        if (!showBucket)
        {
            return;
        }

        var baseHeight = SandSurfaceHeight(hoverX, hoverZ);
        var previewY = activeTool == ToolKind.AddSand
            ? baseHeight + BucketVisualHeight
            : baseHeight;
        var previewPosition = new Vector3(GridLocalX(hoverX), previewY, GridLocalZ(hoverZ));
        preview.transform.position = previewPosition;
        preview.transform.rotation = activeTool == ToolKind.AddSand
            ? Quaternion.Euler(180f, 0f, 0f)
            : Quaternion.identity;

        if (previewFill == null)
        {
            return;
        }

        var showFill = activeTool == ToolKind.DigSand && bucketFill > 0;
        previewFill.SetActive(showFill);
        if (!showFill)
        {
            return;
        }

        var fill01 = Mathf.Clamp01(bucketFill / (float)BucketCapacity());
        var fillHeight = Mathf.Max(BucketFloorHeight, (BucketVisualHeight - BucketFloorHeight * 1.6f) * fill01);
        var innerRadius = BucketVisualRadius - BucketWallThickness - 0.01f;
        previewFill.transform.localPosition = new Vector3(0f, BucketFloorHeight + fillHeight * 0.5f, 0f);
        previewFill.transform.localRotation = Quaternion.identity;
        previewFill.transform.localScale = new Vector3(innerRadius * 2f, fillHeight * 0.5f, innerRadius * 2f);
    }

    private void UpdateWaveVisual()
    {
        if (waveFront == null)
        {
            return;
        }

        if (waveTimeRemaining <= 0f)
        {
            waveFront.transform.position = new Vector3(0f, 0.3f, GridLocalZ(GridSizeZ - 2));
            return;
        }

        var progress = 1f - waveTimeRemaining / WaveDuration;
        var z = Mathf.Lerp(GridLocalZ(GridSizeZ - 2), GridLocalZ(Mathf.RoundToInt(GridSizeZ * 0.36f)), progress);
        var crest = 0.32f + Mathf.Sin(progress * Mathf.PI) * 0.44f;
        waveFront.transform.position = new Vector3(0f, crest, z);
    }

    private string ActiveToolLabel()
    {
        switch (activeTool)
        {
            case ToolKind.AddSand:
                return "Place Mold";
            case ToolKind.DigSand:
                return "Scoop Bucket";
            case ToolKind.CompressSand:
                return "Pack Level";
            case ToolKind.AddWater:
                return "Add Water";
            default:
                return "Tool";
        }
    }

    private string HoverInfo()
    {
        if (!hasHover)
        {
            return "Hover the beach to sculpt sand and watch water find lower ground.";
        }

        var topSand = TopSandY(hoverX, hoverZ);
        var topType = topSand >= 0 ? GetCell(hoverX, topSand, hoverZ) : CellType.Empty;
        return "Col " + hoverX + "," + hoverZ +
            "  Sand " + Mathf.Max(0, topSand + 1) +
            "  Water " + WaterDepthAt(hoverX, hoverZ).ToString("0.0") +
            "  State " + SandStateLabel(topType) +
            "  Bucket " + bucketFill + "/" + BucketCapacity() +
            "  Mold " + SandStateLabel(bucketPackType) +
            "  Flow " + WaterInfluenceAt(hoverX, hoverZ);
    }

    private string WaveStatus()
    {
        if (waveTimeRemaining <= 0f)
        {
            return "Wave idle: press Ready when the castle looks good.";
        }

        return "Wave pulse: " + Mathf.CeilToInt(waveTimeRemaining) + "s  Front " + Mathf.RoundToInt((1f - waveTimeRemaining / WaveDuration) * 100f) + "%";
    }

    private void OnGUI()
    {
        var hudRect = HudRect();
        GUI.Box(hudRect, "");
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 10f, hudRect.width - 24f, 24f), title);
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 34f, hudRect.width - 24f, 38f), objective);
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 72f, hudRect.width - 24f, 22f), templateNote);
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 96f, hudRect.width - 24f, 22f), "Tool: " + ActiveToolLabel() + "  Bucket: " + bucketFill + "/" + BucketCapacity() + "  Pack: " + SandStateLabel(bucketPackType));
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 120f, hudRect.width - 24f, 22f), WaveStatus());
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 144f, hudRect.width - 24f, 22f), HoverInfo());
        GUI.Label(new Rect(hudRect.x + 12f, hudRect.y + 166f, hudRect.width - 24f, 22f), "1 Place  2 Scoop  3 Pack level  4 Water  |  LMB act  |  Space wave");

        if (GUI.Button(ResetButtonRect(), "Reset Sand"))
        {
            StartNewSession();
        }

        if (GUI.Button(WaveButtonRect(), "Ready Wave"))
        {
            TriggerWavePulse();
        }

        DrawToolbar();
    }

    private void DrawToolbar()
    {
        var rect = ToolbarRect();
        GUI.Box(rect, "");
        DrawToolButton(new Rect(rect.x + 12f, rect.y + 12f, 116f, 32f), ToolKind.AddSand, "1 Place");
        DrawToolButton(new Rect(rect.x + 136f, rect.y + 12f, 116f, 32f), ToolKind.DigSand, "2 Scoop");
        DrawToolButton(new Rect(rect.x + 260f, rect.y + 12f, 116f, 32f), ToolKind.CompressSand, "3 Pack");
        DrawToolButton(new Rect(rect.x + 384f, rect.y + 12f, 116f, 32f), ToolKind.AddWater, "4 Water");
    }

    private void DrawToolButton(Rect rect, ToolKind tool, string label)
    {
        var oldColor = GUI.color;
        if (activeTool == tool)
        {
            GUI.color = new Color(0.82f, 0.9f, 1f);
        }

        if (GUI.Button(rect, label))
        {
            activeTool = tool;
        }

        GUI.color = oldColor;
    }

    private Rect HudRect()
    {
        return new Rect(12f, 12f, 710f, 196f);
    }

    private Rect ToolbarRect()
    {
        return new Rect(12f, Screen.height - 60f, 640f, 52f);
    }

    private Rect ResetButtonRect()
    {
        var rect = HudRect();
        return new Rect(rect.x + rect.width - 212f, rect.y + 16f, 94f, 30f);
    }

    private Rect WaveButtonRect()
    {
        var rect = HudRect();
        return new Rect(rect.x + rect.width - 108f, rect.y + 16f, 96f, 30f);
    }

    private Material CreateMaterial(Color color)
    {
        var material = new Material(Shader.Find("Standard"));
        material.color = color;
        return material;
    }

    private Material CreateTransparentMaterial(Color color)
    {
        var material = new Material(Shader.Find("Standard"));
        material.SetFloat("_Mode", 3f);
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.DisableKeyword("_ALPHATEST_ON");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.color = color;
        material.SetFloat("_Glossiness", 0.92f);
        material.SetFloat("_Metallic", 0.02f);
        return material;
    }

    private Material CreateWaterMaterial(Color color)
    {
        var shader = Shader.Find("Unlit/Transparent");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        if (shader != null)
        {
            waterNeedsNormals = false;
            var material = new Material(shader);
            material.color = color;
            return material;
        }

        waterNeedsNormals = true;
        return CreateTransparentMaterial(color);
    }

    private void Paint(GameObject target, Color color)
    {
        var renderer = target.GetComponent<Renderer>();
        if (renderer == null)
        {
            return;
        }

        renderer.sharedMaterial = CreateMaterial(color);
    }

    private int CellIndex(int x, int y, int z)
    {
        return x + GridSizeX * (y + GridSizeY * z);
    }

    private bool InBounds(int x, int y, int z)
    {
        return x >= 0 && x < GridSizeX && y >= 0 && y < GridSizeY && z >= 0 && z < GridSizeZ;
    }

    private bool InBoundsXZ(int x, int z)
    {
        return x >= 0 && x < GridSizeX && z >= 0 && z < GridSizeZ;
    }

    private CellType GetCell(int x, int y, int z)
    {
        if (!InBounds(x, y, z))
        {
            return CellType.Empty;
        }

        return (CellType)cells[CellIndex(x, y, z)];
    }

    private void SetCell(int x, int y, int z, CellType type)
    {
        if (!InBounds(x, y, z))
        {
            return;
        }

        cells[CellIndex(x, y, z)] = (byte)type;
    }

    private int ColumnIndex(int x, int z)
    {
        return x + GridSizeX * z;
    }

    private void MoveCell(int fromIndex, int toIndex)
    {
        cells[toIndex] = cells[fromIndex];
        cells[fromIndex] = (byte)CellType.Empty;
    }

    private bool IsSand(CellType type)
    {
        return type >= CellType.LooseSand && type <= CellType.MoldedSand;
    }

    private bool IsMovableSand(CellType type)
    {
        return type >= CellType.LooseSand && type <= CellType.DenseSand;
    }

    private float SandLevel01(CellType type)
    {
        if (!IsSand(type))
        {
            return 0f;
        }

        if (type == CellType.MoldedSand)
        {
            return 1f;
        }

        return ((int)type - (int)CellType.LooseSand) / 4f;
    }

    private CellType PromoteSand(CellType type)
    {
        if (!IsSand(type) || type == CellType.MoldedSand)
        {
            return type;
        }

        return (CellType)Mathf.Min((int)CellType.Rock, (int)type + 1);
    }

    private CellType DemoteSand(CellType type)
    {
        if (!IsSand(type) || type == CellType.MoldedSand)
        {
            return type;
        }

        return (CellType)Mathf.Max((int)CellType.LooseSand, (int)type - 1);
    }

    private string SandStateLabel(CellType type)
    {
        switch (type)
        {
            case CellType.LooseSand:
                return "Loose";
            case CellType.SettledSand:
                return "Settle-1";
            case CellType.FirmSand:
                return "Settle-2";
            case CellType.DenseSand:
                return "Dense";
            case CellType.Rock:
                return "Rock";
            case CellType.MoldedSand:
                return "Mold";
            default:
                return "-";
        }
    }

    private CellType PackTypeFromLevel(int level)
    {
        return (CellType)((int)CellType.LooseSand + Mathf.Clamp(level, 0, 4));
    }

    private int BucketStampIndex(int localX, int localZ)
    {
        return localX + BucketSpan * localZ;
    }

    private int BucketPayloadMaxHeight()
    {
        var maxHeight = 0;
        for (var i = 0; i < bucketPayloadHeights.Length; i++)
        {
            maxHeight = Mathf.Max(maxHeight, bucketPayloadHeights[i]);
        }

        return maxHeight;
    }

    private int BucketMaxHeight()
    {
        var maxHeight = 0;
        for (var i = 0; i < BucketStampHeights.Length; i++)
        {
            maxHeight = Mathf.Max(maxHeight, BucketStampHeights[i]);
        }

        return maxHeight;
    }

    private int SandCompactionLevel(CellType type)
    {
        if (type == CellType.MoldedSand)
        {
            return (int)CellType.DenseSand - (int)CellType.LooseSand;
        }

        return Mathf.Clamp((int)type - (int)CellType.LooseSand, 0, (int)CellType.Rock - (int)CellType.LooseSand);
    }

    private int BucketCapacity()
    {
        var total = 0;
        for (var i = 0; i < BucketStampHeights.Length; i++)
        {
            total += BucketStampHeights[i];
        }

        return total;
    }

    private int WaterNeighborCount(int x, int y, int z)
    {
        var count = 0;
        if (InBoundsXZ(x + 1, z) && waterAmount[ColumnIndex(x + 1, z)] > 0.08f) count++;
        if (InBoundsXZ(x - 1, z) && waterAmount[ColumnIndex(x - 1, z)] > 0.08f) count++;
        if (InBoundsXZ(x, z + 1) && waterAmount[ColumnIndex(x, z + 1)] > 0.08f) count++;
        if (InBoundsXZ(x, z - 1) && waterAmount[ColumnIndex(x, z - 1)] > 0.08f) count++;
        if (waterAmount[ColumnIndex(x, z)] > 0.08f) count++;
        return count;
    }

    private int WaterInfluenceAt(int x, int z)
    {
        return WaterNeighborCount(x, 0, z);
    }

    private int TopSandY(int x, int z)
    {
        for (var y = GridSizeY - 1; y >= 0; y--)
        {
            var type = GetCell(x, y, z);
            if (IsSand(type))
            {
                return y;
            }
        }

        return -1;
    }

    private int TopWaterY(int x, int z)
    {
        var topSand = TopSandY(x, z);
        if (waterAmount[ColumnIndex(x, z)] <= 0.02f)
        {
            return topSand;
        }

        return topSand + Mathf.Max(1, Mathf.CeilToInt(waterAmount[ColumnIndex(x, z)]));
    }

    private int TopOccupiedY(int x, int z)
    {
        for (var y = GridSizeY - 1; y >= 0; y--)
        {
            if (GetCell(x, y, z) != CellType.Empty)
            {
                return y;
            }
        }

        return -1;
    }

    private float WaterDepthAt(int x, int z)
    {
        return waterAmount[ColumnIndex(x, z)];
    }

    private float ColumnCompaction01(int x, int z)
    {
        var total = 0f;
        var count = 0f;
        for (var y = GridSizeY - 1; y >= 0 && count < 3f; y--)
        {
            var type = GetCell(x, y, z);
            if (!IsSand(type))
            {
                continue;
            }

            total += SandLevel01(type);
            count += 1f;
        }

        return count > 0f ? total / count : 0f;
    }

    private bool WorldToColumn(Vector3 worldPoint, out int x, out int z)
    {
        var localX = worldPoint.x + GridSizeX * CellSize * 0.5f;
        var localZ = worldPoint.z + GridSizeZ * CellSize * 0.5f;
        x = Mathf.FloorToInt(localX / CellSize);
        z = Mathf.FloorToInt(localZ / CellSize);
        return InBoundsXZ(x, z);
    }

    private float GridLocalX(int x)
    {
        return (-GridSizeX * 0.5f + x + 0.5f) * CellSize;
    }

    private float GridLocalZ(int z)
    {
        return (-GridSizeZ * 0.5f + z + 0.5f) * CellSize;
    }

    private float VertexLocalX(int x)
    {
        return (-GridSizeX * 0.5f + x) * CellSize;
    }

    private float VertexLocalZ(int z)
    {
        return (-GridSizeZ * 0.5f + z) * CellSize;
    }

    private float WaterVertexLocalX(int x, int renderX)
    {
        return (-GridSizeX * 0.5f + (x / (float)renderX) * GridSizeX) * CellSize;
    }

    private float WaterVertexLocalZ(int z, int renderZ)
    {
        return (-GridSizeZ * 0.5f + (z / (float)renderZ) * GridSizeZ) * CellSize;
    }

    private void TriggerWavePulse()
    {
        waveTimeRemaining = WaveDuration;
    }

    private void QuitGame()
    {
        #if UNITY_EDITOR
        EditorApplication.isPlaying = false;
        #else
        Application.Quit();
        #endif
    }
}
