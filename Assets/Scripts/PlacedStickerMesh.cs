using UnityEngine;

sealed class PlacedStickerMesh : MonoBehaviour
{
    public Mesh Mesh;

    void OnDestroy() => Destroy(Mesh);
}
