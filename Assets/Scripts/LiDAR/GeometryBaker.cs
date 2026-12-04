using UnityEngine;
using System.Collections.Generic;

public class GeometryBaker : MonoBehaviour
{
    [SerializeField] private LayerMask geometryLayers = ~0;
    [SerializeField] private LayerMask dynamicLayers = 0;
    [SerializeField] private float dynamicRebakeInterval = 0.1f;

    struct GPUTriangle
    {
        public Vector3 v0;
        public float pad0;
        public Vector3 v1;
        public float pad1;
        public Vector3 v2;
        public float pad2;
        public Vector3 normal;
        public int materialIndex;
    }

    public ComputeBuffer TriangleBuffer { get; private set; }
    public int TriangleCount { get; private set; }

    private List<GPUTriangle> staticTriangles = new List<GPUTriangle>();
    private List<GPUTriangle> dynamicTriangles = new List<GPUTriangle>();
    private List<GPUTriangle> combinedTriangles = new List<GPUTriangle>();
    private float lastDynamicBakeTime;
    private bool hasDynamicObjects;

    [Header("Scan Culling")]
    [SerializeField] private float cullMargin = 25f;

    private ComputeBuffer culledBuffer;
    private int culledCapacity;
    private List<GPUTriangle> culledTriangles = new List<GPUTriangle>();
    private Vector3 lastCullCenter;
    private float lastCullRadius = -1f;
    private bool cullInvalidated = true;
    private float lastCullLogTime;

    private List<Vector3> staticCenters = new List<Vector3>();
    private List<float> staticRadii = new List<float>();
    private List<Vector3> dynamicCenters = new List<Vector3>();
    private List<float> dynamicRadii = new List<float>();

    public int CulledTriangleCount { get; private set; }

    public ComputeBuffer GetCulledTriangleBuffer(Vector3 center, float radius, out int count)
    {
        float rebuildDistance = cullMargin * 0.5f;
        bool moved = (center - lastCullCenter).sqrMagnitude > rebuildDistance * rebuildDistance;

        if (cullInvalidated || moved || radius > lastCullRadius || culledBuffer == null)
            RebuildCulledSet(center, radius);

        count = CulledTriangleCount;
        return culledBuffer;
    }

    private void RebuildCulledSet(Vector3 center, float radius)
    {
        float effectiveRadius = radius + cullMargin;
        culledTriangles.Clear();
        FilterInto(staticTriangles, staticCenters, staticRadii, center, effectiveRadius);
        FilterInto(dynamicTriangles, dynamicCenters, dynamicRadii, center, effectiveRadius);

        CulledTriangleCount = culledTriangles.Count;

        if (CulledTriangleCount > 0)
        {
            if (culledBuffer == null || culledCapacity < CulledTriangleCount)
            {
                culledBuffer?.Release();
                culledCapacity = CulledTriangleCount + 4096;
                culledBuffer = new ComputeBuffer(culledCapacity, 64);
            }
            culledBuffer.SetData(culledTriangles, 0, 0, CulledTriangleCount);
        }

        lastCullCenter = center;
        lastCullRadius = radius;
        cullInvalidated = false;

        if (Time.time - lastCullLogTime >= 5f)
        {
            lastCullLogTime = Time.time;
            int total = staticTriangles.Count + dynamicTriangles.Count;
            Debug.Log($"[GeometryBaker] Scan cull: {CulledTriangleCount:N0} / {total:N0} triangles within {effectiveRadius:F0} m of scanner");
        }
    }

    private void FilterInto(List<GPUTriangle> source, List<Vector3> centers, List<float> radii,
                          Vector3 center, float effectiveRadius)
    {
        for (int i = 0; i < source.Count; i++)
        {
            float allowedLimit = effectiveRadius + radii[i];
            if ((centers[i] - center).sqrMagnitude <= allowedLimit * allowedLimit)
                culledTriangles.Add(source[i]);
        }
    }

    private static void CalculateTriangleBounds(List<GPUTriangle> triangles,
                                              List<Vector3> centers, List<float> radii)
    {
        centers.Clear();
        radii.Clear();
        for (int i = 0; i < triangles.Count; i++)
        {
            GPUTriangle tri = triangles[i];
            Vector3 center = (tri.v0 + tri.v1 + tri.v2) / 3f;
            float squaredRadius = Mathf.Max((tri.v0 - center).sqrMagnitude,
                              Mathf.Max((tri.v1 - center).sqrMagnitude, (tri.v2 - center).sqrMagnitude));
            centers.Add(center);
            radii.Add(Mathf.Sqrt(squaredRadius));
        }
    }

    void Start()
    {
        BakeScene();
    }

    void Update()
    {
        if (hasDynamicObjects && Time.time - lastDynamicBakeTime >= dynamicRebakeInterval)
        {
            RebakeDynamic();
            lastDynamicBakeTime = Time.time;
        }
    }

    public void BakeScene()
    {
        MeshFilter[] meshFilters = FindObjectsOfType<MeshFilter>();
        staticTriangles.Clear();

        foreach (MeshFilter meshFilter in meshFilters)
        {
            if (meshFilter.sharedMesh == null) continue;
            if ((geometryLayers & (1 << meshFilter.gameObject.layer)) == 0) continue;

            if (meshFilter.transform.IsChildOf(transform)) continue;

            if ((dynamicLayers & (1 << meshFilter.gameObject.layer)) != 0)
            {
                hasDynamicObjects = true;
                continue;
            }

            BakeMeshFilter(meshFilter, staticTriangles);
        }

        CalculateTriangleBounds(staticTriangles, staticCenters, staticRadii);
        UploadTriangles(staticTriangles);
        cullInvalidated = true;

        float vramMB = (TriangleCount * 64f) / (1024f * 1024f);
        Debug.Log($"[GeometryBaker] Baked: {TriangleCount:N0} static triangles from {meshFilters.Length} meshes | VRAM: {vramMB:F2} MB");

        if (hasDynamicObjects)
        {
            Debug.Log("[GeometryBaker] Dynamic objects detected, enabling periodic re-bake.");
            RebakeDynamic();
        }
    }

    public void RebakeDynamic()
    {
        dynamicTriangles.Clear();

        MeshFilter[] meshFilters = FindObjectsOfType<MeshFilter>();

        foreach (MeshFilter meshFilter in meshFilters)
        {
            if (meshFilter.sharedMesh == null) continue;
            if ((dynamicLayers & (1 << meshFilter.gameObject.layer)) == 0) continue;
            if (meshFilter.transform.IsChildOf(transform)) continue;

            BakeMeshFilter(meshFilter, dynamicTriangles);
        }

        CalculateTriangleBounds(dynamicTriangles, dynamicCenters, dynamicRadii);

        combinedTriangles.Clear();
        combinedTriangles.AddRange(staticTriangles);
        combinedTriangles.AddRange(dynamicTriangles);
        UploadTriangles(combinedTriangles);
        cullInvalidated = true;
    }

    private void BakeMeshFilter(MeshFilter meshFilter, List<GPUTriangle> targetList)
    {
        Mesh mesh = meshFilter.sharedMesh;
        if (mesh == null || !mesh.isReadable) return;
        Transform tf = meshFilter.transform;
        Vector3[] vertices = mesh.vertices;

        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            int[] indices = mesh.GetTriangles(sub);

            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 v0 = tf.TransformPoint(vertices[indices[i]]);
                Vector3 v1 = tf.TransformPoint(vertices[indices[i + 1]]);
                Vector3 v2 = tf.TransformPoint(vertices[indices[i + 2]]);
                Vector3 faceNormal = Vector3.Cross(v1 - v0, v2 - v0).normalized;

                targetList.Add(new GPUTriangle
                {
                    v0 = v0, pad0 = 0f,
                    v1 = v1, pad1 = 0f,
                    v2 = v2, pad2 = 0f,
                    normal = faceNormal,
                    materialIndex = sub
                });
            }
        }
    }

    private void UploadTriangles(List<GPUTriangle> triangles)
    {
        TriangleCount = triangles.Count;

        if (TriangleCount > 0)
        {
            if (TriangleBuffer != null && TriangleBuffer.count < TriangleCount)
            {
                TriangleBuffer.Release();
                TriangleBuffer = null;
            }

            if (TriangleBuffer == null)
                TriangleBuffer = new ComputeBuffer(TriangleCount, 64);

            TriangleBuffer.SetData(triangles.ToArray());
        }
    }

    void OnDestroy()
    {
        TriangleBuffer?.Release();
        culledBuffer?.Release();
    }
}
