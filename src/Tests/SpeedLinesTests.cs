// Nightflow - Speed Lines Tests
// The streaks at high speed must never be in the driver's way: they run past
// beside the road, over the traffic, and go out before they reach the camera

using System.Collections.Generic;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Nightflow.Components;
using Nightflow.Systems;
using Nightflow.Systems.Presentation;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class SpeedLinesTests
    {
        private const float Fast = 84f;     // 302 km/h
        private const float Frame = 1f / 60f;

        // The camera behind a fast car (m)
        private const float CameraBehind = 11f;
        private const float CameraHeight = 4.2f;

        private const float TallestVehicle = 2.5f;

        /// <summary>A run late enough for the road to wind and climb, with the lines switched on.</summary>
        private static RoadSystemsTests.Drive StartDrive(uint seed)
        {
            var drive = new RoadSystemsTests.Drive(seed);
            drive.AddDriving();
            drive.Add<SpeedLinesSystem>();
            drive.StartRun(distance: 6000f, time: 180f);
            return drive;
        }

        /// <summary>One frame at a steady speed; what the car is told to do it also does.</summary>
        private static void Step(RoadSystemsTests.Drive drive, float speed, float seconds = Frame)
        {
            drive.Change(drive.Car, (ref Velocity velocity) => velocity.Forward = speed);
            drive.Step(seconds);
        }

        private static List<Particle> Lines(RoadSystemsTests.Drive drive)
        {
            var lines = new List<Particle>();
            foreach (Particle line in drive.Entities.GetBuffer<Particle>(drive.All<SpeedLineEffect>()[0]))
                lines.Add(line);
            return lines;
        }

        private static IEnumerable<float3> Ends(Particle line)
        {
            float3 half = math.normalize(line.Velocity) * line.Size * 0.5f;
            yield return line.Position - half;
            yield return line.Position + half;
        }

        [Test]
        public void Lines_HangBesideTheRoad_HigherThanAnyVehicle([Values(1u, 2u, 3u)] uint seed)
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed))
            {
                int seen = 0, left = 0;
                for (int frame = 0; frame < 1200; frame++)
                {
                    Step(drive, Fast);
                    foreach (Particle line in Lines(drive))
                    {
                        seen++;
                        if (drive.RoadAt(line.Position.z).OffsetOf(line.Position) < 0f)
                            left++;
                        foreach (float3 end in Ends(line))
                        {
                            RoadSystemsTests.RoadPoint road = drive.RoadAt(end.z);
                            Assert.Greater(math.abs(road.OffsetOf(end)), RoadGrid.Width / 2f + 1f, "outside the barriers");
                            Assert.Greater(road.HeightOf(end), TallestVehicle + 0.5f, "over the traffic");
                        }
                    }
                }

                Assert.Greater(seen, 1200, "there are lines to look at");
                Assert.Greater(math.min(left, seen - left), seen / 4, "on both sides");
            }
        }

        // Beside the road is not enough: seen from behind the car, a line must not
        // lie in front of the road or a car further on either. More than 70 m
        // away a bend may carry the road behind one, no thicker than the line
        [Test]
        public void Lines_NeverCrossTheRoadInThePicture()
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed: 4))
            {
                for (int frame = 0; frame < 1200; frame++)
                {
                    Step(drive, Fast);
                    if (frame % 10 != 0)
                        continue;

                    RoadSystemsTests.RoadPoint start = drive.RoadAt(drive.Position.z - CameraBehind);
                    float3 camera = start.Middle + start.Right * start.OffsetOf(drive.Position) + start.Up * CameraHeight;

                    foreach (Particle line in Lines(drive))
                    foreach (float3 end in Ends(line))
                    {
                        float3 seen = (end - camera) / (end.z - camera.z);
                        for (float ahead = 15f; ahead <= 70f; ahead += 5f)
                        {
                            RoadSystemsTests.RoadPoint road = drive.RoadAt(camera.z + ahead);
                            float3 top = road.Middle + road.Up * TallestVehicle;
                            float half = RoadGrid.Width / 2f;
                            float3 left = (top - road.Right * half - camera) / ahead;
                            float3 right = (top + road.Right * half - camera) / ahead;

                            bool besides = seen.x < left.x || seen.x > right.x;
                            bool above = seen.y > math.max(left.y, right.y);
                            Assert.IsTrue(besides || above, $"a line covers the road {ahead} m ahead");
                        }
                    }
                }
            }
        }

        [Test]
        public void Lines_AreOutBeforeTheyReachTheCamera()
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed: 1))
            {
                for (int frame = 0; frame < 600; frame++)
                {
                    Step(drive, Fast);
                    foreach (Particle line in Lines(drive))
                    foreach (float3 end in Ends(line))
                        Assert.Greater(end.z - drive.Position.z, -CameraBehind + 5f);
                }
            }
        }

        [Test]
        public void Lines_AreNeitherWhiteNorSuddenlyThere()
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed: 1))
            {
                var before = new Dictionary<float3, float>();
                for (int frame = 0; frame < 600; frame++)
                {
                    Step(drive, Fast);
                    var now = new Dictionary<float3, float>();
                    foreach (Particle line in Lines(drive))
                    {
                        Assert.Less(math.cmin(line.Color.xyz), 0.5f * math.cmax(line.Color.xyz), "a colour, not white");

                        // They keep still, so a place names a line
                        now[line.Position] = line.Color.w;
                        before.TryGetValue(line.Position, out float brightness);
                        Assert.Less(math.abs(line.Color.w - brightness), 0.12f, "comes gently");
                    }

                    foreach (KeyValuePair<float3, float> line in before)
                        if (!now.ContainsKey(line.Key))
                            Assert.Less(line.Value, 0.12f, "goes gently");
                    before = now;
                }
            }
        }

        [Test]
        public void Lines_DoNotComeInASwarmAfterALongFrame()
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed: 1))
            {
                int most = 0;
                for (int frame = 0; frame < 600; frame++)
                {
                    Step(drive, Fast);
                    most = math.max(most, Lines(drive).Count);
                }

                Step(drive, Fast, seconds: 1f);
                Assert.LessOrEqual(Lines(drive).Count, most);
                Assert.Less(most, 25);
            }
        }

        // Its walls are closer than any line
        [Test]
        public void Lines_AreNotInTunnels()
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed: 1))
            {
                for (int frame = 0; frame < 120; frame++)
                {
                    foreach (Entity segment in drive.All<TrackSegment>())
                        if (!drive.Entities.HasComponent<TunnelData>(segment))
                            drive.Entities.AddComponentData(segment, new TunnelData());

                    Step(drive, Fast);
                    Assert.IsEmpty(Lines(drive));
                }
            }
        }

        [TestCase(30f)]     // 108 km/h
        [TestCase(0f)]
        public void Lines_AreOnlyThereAtHighSpeed(float speed)
        {
            using (RoadSystemsTests.Drive drive = StartDrive(seed: 1))
            {
                for (int frame = 0; frame < 120; frame++)
                    Step(drive, Fast);
                Assert.IsNotEmpty(Lines(drive));

                Step(drive, speed);
                Step(drive, speed);
                Assert.IsEmpty(Lines(drive), "none is left hanging in the air when the car has slowed down");
            }
        }

        [Test]
        public void Lines_AreAsManyAndAsBrightAtAnyFrameRate()
        {
            float Light(float frameRate)
            {
                using (RoadSystemsTests.Drive drive = StartDrive(seed: 1))
                {
                    // Long enough for the chance in their places to even out
                    float light = 0f;
                    int frames = (int)(60f * frameRate);
                    for (int frame = 0; frame < frames; frame++)
                    {
                        Step(drive, Fast, 1f / frameRate);
                        foreach (Particle line in Lines(drive))
                            light += line.Color.w / frames;
                    }

                    return light;
                }
            }

            float usual = Light(60f);
            Assert.AreEqual(usual, Light(20f), 0.2f * usual);
            Assert.AreEqual(usual, Light(144f), 0.2f * usual);
        }

        // The blur behind the camera takes what is above it for a ceiling. With
        // the slow blend of the light the stars were smeared for seconds
        [Test]
        public void Tunnel_IsOnlyAroundThePlacesBetweenItsOpenings()
        {
            var first = new TrackSegment { StartZ = 1000f, EndZ = 1200f };
            var last = new TrackSegment { StartZ = 1200f, EndZ = 1400f };
            var entry = new TunnelData { IsEntry = true };
            var exit = new TunnelData { IsExit = true };

            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, entry, 999f), "in front of it");
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, entry, 1000f), 1e-4f, "it starts gently");
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(first, entry, 1020f));
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(first, entry, 1200f), "no gap between two segments");
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(last, exit, 1200f));
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(last, exit, 1380f));
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(last, exit, 1400f), 1e-4f, "it ends gently");
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(last, exit, 1401f), "behind it");
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, entry, 1201f), "each segment only speaks for itself");
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(last, exit, 1199f), "each segment only speaks for itself");

            var middle = new TunnelData();
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, middle, 999f));
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(first, middle, 1000f), "a tunnel goes on through it");
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(first, middle, 1100f));
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, middle, 1201f));

            var both = new TunnelData { IsEntry = true, IsExit = true };
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, both, 1000f), 1e-4f);
            Assert.AreEqual(1f, TunnelSystem.GetEnclosure(first, both, 1100f));
            Assert.AreEqual(0f, TunnelSystem.GetEnclosure(first, both, 1200f), 1e-4f);
        }
    }
}
