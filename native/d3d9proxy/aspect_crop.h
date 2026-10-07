#ifndef GIZMO86_ASPECT_CROP_H
#define GIZMO86_ASPECT_CROP_H

#include <windows.h>
#include <float.h>
#include <stdint.h>
#include <string.h>
#include <math.h>

static BOOL BridgeCropFiniteFloat(float value) {
    return value == value && value <= FLT_MAX && value >= -FLT_MAX;
}

/*
 * Build a cropped copy of a four-vertex XYZRHW/DIFFUSE/TEX1 quad.
 * anchorX/Y are screen-edge anchors: 0 keeps the left/top edge and 1 keeps
 * the right/bottom edge. The input buffer must be readable and the output
 * must be a separate, non-overlapping 112-byte buffer. FALSE means the caller
 * should keep using the original vertices.
 */
static BOOL BridgeCropQuad(float sourceAspect, float anchorX, float anchorY,
                           const void *vertices, BYTE adjusted[112]) {
    enum { kVertexCount = 4, kVertexStride = 28, kUvOffset = 20, kBufferSize = 112 };
    float x[kVertexCount], y[kVertexCount], u[kVertexCount], v[kVertexCount];
    double minX, maxX, minY, maxY, minU, maxU, minV, maxV;
    double targetAspect, spanU, spanV, keptU, keptV;
    double leftU = 0.0, rightU = 0.0, topV = 0.0, bottomV = 0.0;
    unsigned leftCount = 0, rightCount = 0, topCount = 0, bottomCount = 0;
    BOOL uForward, vForward, cropU = FALSE, cropV = FALSE;
    double cropStartU, cropStartV;
    BYTE copy[kBufferSize];
    uintptr_t srcAddress, dstAddress;
    int i;

    if (!vertices || !adjusted || !BridgeCropFiniteFloat(sourceAspect) || sourceAspect <= 0.0f ||
        !BridgeCropFiniteFloat(anchorX) || anchorX < 0.0f || anchorX > 1.0f ||
        !BridgeCropFiniteFloat(anchorY) || anchorY < 0.0f || anchorY > 1.0f)
        return FALSE;

    srcAddress = (uintptr_t)vertices;
    dstAddress = (uintptr_t)adjusted;
    if ((srcAddress <= dstAddress && dstAddress - srcAddress < kBufferSize) ||
        (dstAddress < srcAddress && srcAddress - dstAddress < kBufferSize))
        return FALSE;

    memcpy(copy, vertices, kBufferSize);
    for (i = 0; i < kVertexCount; ++i) {
        memcpy(&x[i], copy + i * kVertexStride, sizeof(float));
        memcpy(&y[i], copy + i * kVertexStride + 4, sizeof(float));
        memcpy(&u[i], copy + i * kVertexStride + kUvOffset, sizeof(float));
        memcpy(&v[i], copy + i * kVertexStride + kUvOffset + 4, sizeof(float));
        if (!BridgeCropFiniteFloat(x[i]) || !BridgeCropFiniteFloat(y[i]) ||
            !BridgeCropFiniteFloat(u[i]) || !BridgeCropFiniteFloat(v[i]) ||
            u[i] < 0.0f || u[i] > 1.001f || v[i] < 0.0f || v[i] > 1.001f)
            return FALSE;
    }

    minX = maxX = x[0];
    minY = maxY = y[0];
    minU = maxU = u[0];
    minV = maxV = v[0];
    for (i = 1; i < kVertexCount; ++i) {
        if (x[i] < minX) minX = x[i];
        if (x[i] > maxX) maxX = x[i];
        if (y[i] < minY) minY = y[i];
        if (y[i] > maxY) maxY = y[i];
        if (u[i] < minU) minU = u[i];
        if (u[i] > maxU) maxU = u[i];
        if (v[i] < minV) minV = v[i];
        if (v[i] > maxV) maxV = v[i];
    }
    if (!(maxX > minX) || !(maxY > minY) || !(maxU > minU) || !(maxV > minV))
        return FALSE;

    spanU = maxU - minU;
    spanV = maxV - minV;
    targetAspect = (maxX - minX) / (maxY - minY);
    if (!(targetAspect > 0.0) || targetAspect > DBL_MAX || targetAspect < DBL_MIN)
        return FALSE;
    {
        double sourceAspectDouble = (double)sourceAspect;
        double aspectDelta = targetAspect - sourceAspectDouble;
        double tolerance = sourceAspectDouble * 1.0e-6;
        if (aspectDelta <= tolerance && aspectDelta >= -tolerance)
            return FALSE;
    }

    /* Determine UV direction from the screen's left/right and top/bottom edges. */
    for (i = 0; i < kVertexCount; ++i) {
        if ((double)x[i] == minX) { leftU += u[i]; ++leftCount; }
        if ((double)x[i] == maxX) { rightU += u[i]; ++rightCount; }
        if ((double)y[i] == minY) { topV += v[i]; ++topCount; }
        if ((double)y[i] == maxY) { bottomV += v[i]; ++bottomCount; }
    }
    if (!leftCount || !rightCount || !topCount || !bottomCount)
        return FALSE;
    uForward = rightU / rightCount >= leftU / leftCount;
    vForward = bottomV / bottomCount >= topV / topCount;

    keptU = spanU;
    keptV = spanV;
    if (targetAspect > (double)sourceAspect) {
        keptV = spanV * (double)sourceAspect / targetAspect;
        if (keptV < spanV) cropV = TRUE;
    } else if (targetAspect < (double)sourceAspect) {
        keptU = spanU * targetAspect / (double)sourceAspect;
        if (keptU < spanU) cropU = TRUE;
    }
    if (!cropU && !cropV)
        return FALSE;
    if (!(keptU > 0.0) || !(keptV > 0.0) || keptU > spanU || keptV > spanV)
        return FALSE;

    cropStartU = uForward ? minU + (spanU - keptU) * (double)anchorX
                          : maxU - (spanU - keptU) * (double)anchorX - keptU;
    cropStartV = vForward ? minV + (spanV - keptV) * (double)anchorY
                          : maxV - (spanV - keptV) * (double)anchorY - keptV;

    for (i = 0; i < kVertexCount; ++i) {
        double uFraction = uForward ? ((double)u[i] - minU) / spanU
                                    : (maxU - (double)u[i]) / spanU;
        double vFraction = vForward ? ((double)v[i] - minV) / spanV
                                    : (maxV - (double)v[i]) / spanV;
        double newU = uForward ? cropStartU + uFraction * keptU
                               : cropStartU + keptU - uFraction * keptU;
        double newV = vForward ? cropStartV + vFraction * keptV
                               : cropStartV + keptV - vFraction * keptV;
        float outU = (float)newU, outV = (float)newV;
        memcpy(copy + i * kVertexStride + kUvOffset, &outU, sizeof(outU));
        memcpy(copy + i * kVertexStride + kUvOffset + 4, &outV, sizeof(outV));
    }

    memcpy(adjusted, copy, kBufferSize);
    return TRUE;
}

/* Fit the complete source frame inside the existing screen-space quad. */
static BOOL BridgeFitQuad(float sourceAspect, const void *vertices, BYTE adjusted[112]) {
    enum { kVertexCount = 4, kVertexStride = 28, kBufferSize = 112 };
    float x[kVertexCount], y[kVertexCount];
    double minX, maxX, minY, maxY, targetAspect, sourceAspectDouble;
    double centerX, centerY, scaleX = 1.0, scaleY = 1.0;
    BYTE copy[kBufferSize];
    uintptr_t srcAddress, dstAddress;
    int i;

    if (!vertices || !adjusted || !BridgeCropFiniteFloat(sourceAspect) || sourceAspect <= 0.0f)
        return FALSE;

    srcAddress = (uintptr_t)vertices;
    dstAddress = (uintptr_t)adjusted;
    if ((srcAddress <= dstAddress && dstAddress - srcAddress < kBufferSize) ||
        (dstAddress < srcAddress && srcAddress - dstAddress < kBufferSize))
        return FALSE;

    memcpy(copy, vertices, kBufferSize);
    for (i = 0; i < kVertexCount; ++i) {
        memcpy(&x[i], copy + i * kVertexStride, sizeof(float));
        memcpy(&y[i], copy + i * kVertexStride + 4, sizeof(float));
        if (!BridgeCropFiniteFloat(x[i]) || !BridgeCropFiniteFloat(y[i]))
            return FALSE;
    }

    minX = maxX = x[0];
    minY = maxY = y[0];
    for (i = 1; i < kVertexCount; ++i) {
        if (x[i] < minX) minX = x[i];
        if (x[i] > maxX) maxX = x[i];
        if (y[i] < minY) minY = y[i];
        if (y[i] > maxY) maxY = y[i];
    }
    if (!(maxX > minX) || !(maxY > minY))
        return FALSE;

    targetAspect = (maxX - minX) / (maxY - minY);
    if (!(targetAspect > 0.0) || targetAspect > DBL_MAX || targetAspect < DBL_MIN)
        return FALSE;
    sourceAspectDouble = (double)sourceAspect;
    if (targetAspect - sourceAspectDouble <= sourceAspectDouble * 1.0e-6 &&
        targetAspect - sourceAspectDouble >= -sourceAspectDouble * 1.0e-6)
        return FALSE;

    centerX = (minX + maxX) * 0.5;
    centerY = (minY + maxY) * 0.5;
    if (targetAspect > sourceAspectDouble)
        scaleX = sourceAspectDouble / targetAspect;
    else
        scaleY = targetAspect / sourceAspectDouble;

    for (i = 0; i < kVertexCount; ++i) {
        float fittedX = (float)(centerX + ((double)x[i] - centerX) * scaleX);
        float fittedY = (float)(centerY + ((double)y[i] - centerY) * scaleY);
        memcpy(copy + i * kVertexStride, &fittedX, sizeof(fittedX));
        memcpy(copy + i * kVertexStride + 4, &fittedY, sizeof(fittedY));
    }

    memcpy(adjusted, copy, kBufferSize);
    return TRUE;
}
#endif /* GIZMO86_ASPECT_CROP_H */