using UnityEngine;
using UnityEngine.UI;

public sealed class CStudyLine : Image
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        float pixel = 1f / Mathf.Max(.01f, Mathf.Abs(rectTransform.lossyScale.y));
        float feather = Mathf.Min(pixel, rect.height) * .5f;
        Color32 solid = color;
        Color32 clear = solid;
        clear.a = 0;

        for (int i = 0; i < 4; i++)
        {
            float y = i < 2 ? rect.yMin : rect.yMax;
            y += i is 0 or 2 ? -feather : feather;
            Color32 tint = i is 0 or 3 ? clear : solid;
            mesh.AddVert(new Vector3(rect.xMin, y), tint, Vector2.zero);
            mesh.AddVert(new Vector3(rect.xMax, y), tint, Vector2.zero);

            if (i > 0)
            {
                int a = i * 2;
                mesh.AddTriangle(a - 2, a, a + 1);
                mesh.AddTriangle(a - 2, a + 1, a - 1);
            }
        }
    }
}
