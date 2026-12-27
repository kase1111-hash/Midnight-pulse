// ============================================================================
// Nightflow - Camera Relative
// Exact depth, however far the player has driven
// ============================================================================

#ifndef NIGHTFLOW_CAMERA_RELATIVE_INCLUDED
#define NIGHTFLOW_CAMERA_RELATIVE_INCLUDED

// Object space to clip space, like TransformObjectToHClip, but by way of the
// distance to the camera. The road never ends, and tens of kilometers from the
// origin a float only has steps of several millimeters. Multiplied with the
// view-projection matrix in one go, that error ends up in the depth: lamps and
// license plates sink into the cars, lane markings into the road.
float4 ObjectToClip(float3 positionOS)
{
    float4x4 toWorld = GetObjectToWorldMatrix();
    float3 fromCamera = mul((float3x3)toWorld, positionOS) + (toWorld._m03_m13_m23 - GetCameraPositionWS());
    return mul(GetViewToHClipMatrix(), float4(mul((float3x3)GetWorldToViewMatrix(), fromCamera), 1.0));
}

#endif
