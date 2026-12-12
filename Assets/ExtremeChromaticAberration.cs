using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[Serializable, VolumeComponentMenu("Custom/Extreme Chromatic Aberration")]
public class ExtremeChromaticAberration : VolumeComponent, IPostProcessComponent
{
    [Tooltip("Can exceed 1.0 freely.")]
    public FloatParameter intensity = new FloatParameter(0f);
    public FloatParameter edgeFalloff = new FloatParameter(1f);

    public bool IsActive() => intensity.value > 0f;
    public bool IsTileCompatible() => false;
}
