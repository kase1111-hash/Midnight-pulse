// ============================================================================
// Nightflow - Spline Utilities
// Hermite spline evaluation and frame generation
// ============================================================================

using Unity.Collections;
using Unity.Mathematics;

namespace Nightflow.Utilities
{
    /// <summary>
    /// Static utilities for Hermite spline operations.
    /// Used by TrackGenerationSystem and LaneMagnetismSystem.
    ///
    /// Not marked [BurstCompile]: Burst would treat each method as an entry
    /// point, which cannot take float3 by value. Called from a Burst-compiled
    /// system the methods are compiled with it anyway.
    /// </summary>
    public static class SplineUtilities
    {
        // The road leans into its bends: by this much per 1/m of curvature (rad),
        // and never by more than the maximum (rad, ~11 degrees)
        private const float BankPerCurvature = 26f;
        private const float MaxBankAngle = 0.2f;

        /// <summary>
        /// Evaluates cubic Hermite spline position at parameter t.
        /// S(t) = (2t³-3t²+1)P₀ + (t³-2t²+t)T₀ + (-2t³+3t²)P₁ + (t³-t²)T₁
        /// </summary>
        public static float3 EvaluatePosition(float3 p0, float3 t0, float3 p1, float3 t1, float t)
        {
            // Clamp t to valid range [0, 1] to prevent invalid geometry
            t = math.saturate(t);

            float t2 = t * t;
            float t3 = t2 * t;

            float h00 = 2f * t3 - 3f * t2 + 1f;   // (2t³-3t²+1)
            float h10 = t3 - 2f * t2 + t;          // (t³-2t²+t)
            float h01 = -2f * t3 + 3f * t2;        // (-2t³+3t²)
            float h11 = t3 - t2;                   // (t³-t²)

            return h00 * p0 + h10 * t0 + h01 * p1 + h11 * t1;
        }

        /// <summary>
        /// Evaluates cubic Hermite spline first derivative (tangent) at parameter t.
        /// S'(t) = (6t²-6t)P₀ + (3t²-4t+1)T₀ + (-6t²+6t)P₁ + (3t²-2t)T₁
        /// </summary>
        public static float3 EvaluateTangent(float3 p0, float3 t0, float3 p1, float3 t1, float t)
        {
            // Clamp t to valid range [0, 1] to prevent invalid values
            t = math.saturate(t);

            float t2 = t * t;

            float h00 = 6f * t2 - 6f * t;          // (6t²-6t)
            float h10 = 3f * t2 - 4f * t + 1f;     // (3t²-4t+1)
            float h01 = -6f * t2 + 6f * t;         // (-6t²+6t)
            float h11 = 3f * t2 - 2f * t;          // (3t²-2t)

            return h00 * p0 + h10 * t0 + h01 * p1 + h11 * t1;
        }

        /// <summary>
        /// Evaluates cubic Hermite spline second derivative at parameter t.
        /// S''(t) = (12t-6)P₀ + (6t-4)T₀ + (-12t+6)P₁ + (6t-2)T₁
        /// </summary>
        public static float3 EvaluateSecondDerivative(float3 p0, float3 t0, float3 p1, float3 t1, float t)
        {
            // Clamp t to valid range [0, 1] to prevent invalid values
            t = math.saturate(t);

            float h00 = 12f * t - 6f;              // (12t-6)
            float h10 = 6f * t - 4f;               // (6t-4)
            float h01 = -12f * t + 6f;             // (-12t+6)
            float h11 = 6f * t - 2f;               // (6t-2)

            return h00 * p0 + h10 * t0 + h01 * p1 + h11 * t1;
        }

        /// <summary>
        /// Computes curvature at parameter t.
        /// κ(t) = ‖S'(t) × S''(t)‖ / ‖S'(t)‖³
        /// </summary>
        public static float EvaluateCurvature(float3 p0, float3 t0, float3 p1, float3 t1, float t)
        {
            // Clamp t to valid range [0, 1] to prevent invalid values
            t = math.saturate(t);

            float3 d1 = EvaluateTangent(p0, t0, p1, t1, t);
            float3 d2 = EvaluateSecondDerivative(p0, t0, p1, t1, t);

            float3 cross = math.cross(d1, d2);
            float crossMag = math.length(cross);
            float d1Mag = math.length(d1);

            if (d1Mag < 0.0001f) return 0f;

            return crossMag / (d1Mag * d1Mag * d1Mag);
        }

        /// <summary>
        /// Signed horizontal curvature at parameter t (1/m): positive when the
        /// road bends right (toward the frame's +right), negative when it bends
        /// left. v² × this is the lateral acceleration needed to follow it.
        /// κ_h(t) = (S'(t) × S''(t)).y / ‖S'(t)‖³
        /// </summary>
        public static float EvaluateSignedCurvature(float3 p0, float3 t0, float3 p1, float3 t1, float t)
        {
            t = math.saturate(t);

            float3 d1 = EvaluateTangent(p0, t0, p1, t1, t);
            float3 d2 = EvaluateSecondDerivative(p0, t0, p1, t1, t);

            float d1Mag = math.length(d1);
            if (d1Mag < 0.0001f) return 0f;

            return math.cross(d1, d2).y / (d1Mag * d1Mag * d1Mag);
        }

        /// <summary>
        /// Builds orthonormal Frenet frame at spline point.
        /// Forward: F(t) = normalize(S'(t))
        /// Right: R(t) = normalize(F(t) × Up)
        /// Up': U'(t) = R(t) × F(t)
        /// </summary>
        public static void BuildFrenetFrame(float3 tangent, out float3 forward, out float3 right, out float3 up)
        {
            forward = math.normalizesafe(tangent, new float3(0, 0, 1));

            // Use world up as reference
            float3 worldUp = new float3(0, 1, 0);

            // Handle near-vertical tangents
            if (math.abs(math.dot(forward, worldUp)) > 0.99f)
            {
                worldUp = new float3(0, 0, 1);
            }

            right = math.normalize(math.cross(worldUp, forward));
            up = math.cross(forward, right);
        }

        /// <summary>
        /// How far the road leans into a bend of this curvature (rad, + = right
        /// side down, as in a bend to the right).
        /// </summary>
        public static float BankAngle(float signedCurvature)
        {
            return math.clamp(BankPerCurvature * signedCurvature, -MaxBankAngle, MaxBankAngle);
        }

        /// <summary>
        /// Builds the road's frame at specific spline parameter. Right and up
        /// lean with the road into its bends, forward runs along it.
        /// </summary>
        public static void BuildFrameAtT(float3 p0, float3 t0, float3 p1, float3 t1, float t,
                                         out float3 position, out float3 forward, out float3 right, out float3 up)
        {
            position = EvaluatePosition(p0, t0, p1, t1, t);
            float3 tangent = EvaluateTangent(p0, t0, p1, t1, t);
            BuildFrenetFrame(tangent, out forward, out float3 levelRight, out float3 levelUp);

            math.sincos(BankAngle(EvaluateSignedCurvature(p0, t0, p1, t1, t)), out float sin, out float cos);
            right = levelRight * cos - levelUp * sin;
            up = levelUp * cos + levelRight * sin;
        }

        /// <summary>
        /// Height above sea level of a point that floats this far over the road,
        /// at its place in x and z. The road there is taken as the plane through
        /// the given point of its center line: along a slope and to the sides of
        /// a leaning road it is higher or lower than the center line itself.
        /// </summary>
        /// <param name="place">Where to measure; its own height does not matter.</param>
        /// <param name="roadPoint">Point of the center line with the same z.</param>
        /// <param name="roadUp">The road's up there.</param>
        /// <param name="clearance">Distance from the road's surface (m).</param>
        public static float HeightOverRoad(float3 place, float3 roadPoint, float3 roadUp, float clearance)
        {
            return roadPoint.y + (clearance - math.dot(place.xz - roadPoint.xz, roadUp.xz)) / roadUp.y;
        }

        /// <summary>
        /// Finds the parameter t where the spline reaches a world z. The share
        /// of the segment's z span is not t: the further a bend turns the road
        /// away from +Z, the slower z grows along it, so taking one for the
        /// other gives a point up to ~2.5 m along the road from the one meant.
        /// Newton's method from that share; the result is clamped to [0, 1].
        /// </summary>
        public static float ParameterAtZ(float3 p0, float3 t0, float3 p1, float3 t1, float z)
        {
            float length = p1.z - p0.z;
            if (math.abs(length) < 0.001f) return 0f;

            float t = math.saturate((z - p0.z) / length);

            // Three steps take the largest starting error to float precision
            for (int i = 0; i < 3; i++)
            {
                float slope = EvaluateTangent(p0, t0, p1, t1, t).z;
                if (math.abs(slope) < 0.001f) break; // Sideways here: no step to take

                t = math.saturate(t - (EvaluatePosition(p0, t0, p1, t1, t).z - z) / slope);
            }

            return t;
        }

        /// <summary>
        /// How fast a car that keeps to the road's direction slides sideways
        /// (m/s, + = right), as measured from the center line at the same z.
        /// Where the road heads away from +Z, that point is not the one right
        /// beside the car: in a bend the road has another direction there, and
        /// a car that takes it for its own gets closer to the center line or
        /// further away from it. It has to steer against this to hold its lane.
        /// </summary>
        /// <param name="forward">The road's direction at that point.</param>
        /// <param name="offset">Distance of the car from the center line (m, + = right).</param>
        /// <param name="speed">Speed along the road (m/s).</param>
        /// <param name="signedCurvature">The road's curvature there (1/m, + = right).</param>
        public static float SidewaysDrift(float3 forward, float offset, float speed, float signedCurvature)
        {
            return -offset * forward.x / math.max(forward.z, 0.1f) * speed * signedCurvature;
        }

        /// <summary>
        /// Gets lane center position offset from spline center.
        /// S_i(t) = S(t) + R(t) × (i × w)
        /// </summary>
        public static float3 GetLanePosition(float3 splinePos, float3 right, int laneIndex, float laneWidth)
        {
            // Lane 0 = leftmost, lanes increase to the right
            // Center of 4 lanes: indices 0,1,2,3 → offsets -1.5, -0.5, 0.5, 1.5 lane widths
            float offset = (laneIndex - 1.5f) * laneWidth;
            return splinePos + right * offset;
        }

        /// <summary>
        /// Smoothstep interpolation for lane changes.
        /// λ(t) = 3t² - 2t³
        /// </summary>
        public static float Smoothstep(float t)
        {
            t = math.saturate(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Approximate arc length of spline segment using numerical integration.
        /// </summary>
        public static float ApproximateArcLength(float3 p0, float3 t0, float3 p1, float3 t1, int samples = 16)
        {
            return ApproximateArcLengthTo(p0, t0, p1, t1, 1f, samples);
        }

        /// <summary>
        /// Approximate arc length of the spline segment from t=0 to t=tEnd via trapezoidal sampling.
        /// </summary>
        public static float ApproximateArcLengthTo(float3 p0, float3 t0, float3 p1, float3 t1, float tEnd, int samples = 16)
        {
            tEnd = math.saturate(tEnd);
            if (tEnd <= 0f || samples <= 0) return 0f;

            float length = 0f;
            float3 prevPos = p0;

            for (int i = 1; i <= samples; i++)
            {
                float t = (i / (float)samples) * tEnd;
                float3 pos = EvaluatePosition(p0, t0, p1, t1, t);
                length += math.distance(prevPos, pos);
                prevPos = pos;
            }

            return length;
        }

        /// <summary>
        /// Finds parameter t for a given arc length along the spline.
        /// Uses binary search with proper partial arc-length integration so the returned t
        /// is accurate for non-uniform Hermite splines.
        /// </summary>
        public static float ArcLengthToParameter(float3 p0, float3 t0, float3 p1, float3 t1,
                                                  float targetLength, float totalLength, int iterations = 8)
        {
            if (targetLength <= 0) return 0f;
            if (targetLength >= totalLength) return 1f;

            float tLow = 0f;
            float tHigh = 1f;

            for (int i = 0; i < iterations; i++)
            {
                float tMid = (tLow + tHigh) * 0.5f;
                float lengthAtMid = ApproximateArcLengthTo(p0, t0, p1, t1, tMid, 8);

                if (lengthAtMid < targetLength)
                    tLow = tMid;
                else
                    tHigh = tMid;
            }

            return (tLow + tHigh) * 0.5f;
        }

        /// <summary>
        /// Fills the array with the parameters of evenly spaced points on the
        /// spline: the first is t=0, the last t=1, and all neighbors are the
        /// same distance apart. Even steps in t need not be: with short
        /// tangents a step covers far more road mid-segment than at the joints.
        /// </summary>
        public static void EvenlySpacedParameters(float3 p0, float3 t0, float3 p1, float3 t1,
                                                  NativeArray<float> parameters)
        {
            int last = parameters.Length - 1;
            if (last < 0) return;

            const int samples = 256;
            float totalLength = ApproximateArcLength(p0, t0, p1, t1, samples);

            parameters[0] = 0f;
            int next = 1;
            float length = 0f;
            float3 prevPos = p0;

            // Walk the spline once and note where each point falls
            for (int i = 1; i <= samples && next < last; i++)
            {
                float3 pos = EvaluatePosition(p0, t0, p1, t1, i / (float)samples);
                float step = math.distance(prevPos, pos);

                while (next < last && length + step >= totalLength * next / last)
                {
                    float share = (totalLength * next / last - length) / math.max(step, 1e-6f);
                    parameters[next] = (i - 1 + share) / samples;
                    next++;
                }

                length += step;
                prevPos = pos;
            }

            // Never needed for a road; without it a broken spline (NaN) would leave
            // the rest of the array as it was
            for (; next < last; next++)
                parameters[next] = next / (float)last;

            if (last > 0)
                parameters[last] = 1f;
        }

        /// <summary>
        /// Generates deterministic random value from seed and index.
        /// </summary>
        public static uint Hash(uint seed, uint index)
        {
            uint hash = seed;
            hash ^= index;
            hash *= 0x85ebca6b;
            hash ^= hash >> 13;
            hash *= 0xc2b2ae35;
            hash ^= hash >> 16;
            return hash;
        }

        /// <summary>
        /// Converts hash to float in range [0, 1].
        /// </summary>
        public static float HashToFloat(uint hash)
        {
            return (hash & 0x7FFFFF) / (float)0x7FFFFF;
        }

        /// <summary>
        /// Converts hash to float in range [min, max].
        /// </summary>
        public static float HashToFloatRange(uint hash, float min, float max)
        {
            return min + HashToFloat(hash) * (max - min);
        }
    }
}
