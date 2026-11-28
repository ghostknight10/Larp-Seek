using UnityEngine;

/// <summary>
/// Limits how far the local Seeker can see without a hard cut-off: the retro post pass pixelates
/// objects more and more with distance and sinks them into dark fog (see RetroScreenEffect /
/// LarpSeekRetroScreen pass 1). Walking closer makes the scene resolve from thick pixels into real
/// detail. The camera far-clip sits just past the fully-fogged distance so nothing behind the fog
/// is rendered at all. Hiders (and the Seeker once downed / in the menu) see normally.
/// </summary>
public static class SeekerVision
{
    static bool s_Active;
    static Camera s_Cam;
    static float s_SavedFar = -1f;
    static CameraClearFlags s_SavedClear;
    static Color s_SavedBg;
    static float s_Distance = -1f;

    public static void Apply(Camera cam, bool limited, float distance)
    {
        if (limited && cam != null)
        {
            if (!s_Active || s_Cam != cam)
            {
                Restore();
                s_SavedFar = cam.farClipPlane;
                s_SavedClear = cam.clearFlags;
                s_SavedBg = cam.backgroundColor;
                s_Cam = cam;
                s_Active = true;
                s_Distance = -1f;
            }
            if (!Mathf.Approximately(s_Distance, distance))
            {
                s_Distance = distance;
                cam.farClipPlane = distance * 1.45f + 1f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = RetroScreenEffect.VisionFogColor;
                RetroScreenEffect.SetSeekerVision(cam, distance);
            }
        }
        else if (s_Active)
        {
            Restore();
        }
    }

    static void Restore()
    {
        if (!s_Active) return;
        if (s_Cam != null)
        {
            s_Cam.farClipPlane = s_SavedFar;
            s_Cam.clearFlags = s_SavedClear;
            s_Cam.backgroundColor = s_SavedBg;
        }
        RetroScreenEffect.SetSeekerVision(null, 0f);
        s_Active = false;
        s_Cam = null;
        s_Distance = -1f;
    }
}
