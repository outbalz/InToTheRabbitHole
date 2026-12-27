using UnityEngine;

public sealed class CMusicWidth : MonoBehaviour
{
    internal volatile float Width = 1;

    private void OnAudioFilterRead(float[] data, int channels)
    {
        float width = Width;

        if (channels != 2 || width == 1)
        {
            return;
        }

        for (int i = 0; i < data.Length; i += 2)
        {
            float center = (data[i] + data[i + 1]) * .5f;
            float side = (data[i] - data[i + 1]) * .5f * width;
            data[i] = center + side;
            data[i + 1] = center - side;
        }
    }
}
