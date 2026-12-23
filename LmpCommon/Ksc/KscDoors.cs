using System;
using System.Collections.Generic;

namespace LmpCommon.Ksc
{
    /// <summary>
    /// The way along the ground from a place to the nearest door.
    /// </summary>
    public struct WayToDoor
    {
        public double X;
        public double Z;
        public double Meters => Math.Sqrt(X * X + Z * Z);
    }

    /// <summary>
    /// Where the doors of the buildings are. Every level of a building is another model with other doors.
    /// </summary>
    public static class KscDoors
    {
        /// <summary>Some doors have steps or a platform in front of them that a kerbal cannot climb.</summary>
        public const double Reach = 4;

        /// <summary>
        /// For each level the left and right end of every door: x1, z1, x2, z2 in KSP's coordinates of the building. Measured from KSP's models.
        /// The second level of the tracking station has a scaffold around it, so its doors are there.
        /// </summary>
        private static readonly Dictionary<KscBuilding, double[][,]> Doors = new Dictionary<KscBuilding, double[][,]>
        {
            [KscBuilding.VehicleAssembly] = new[]
            {
                new double[,]
                {
                    { -12.8, -12.5, -12.8, 12 }, { -13.1, -17.5, -13.1, -15.8 }, { -69.7, 7.5, -69.7, -8 },
                    { -68.9, -10.5, -68.9, -12 }
                },
                new double[,]
                {
                    { 34.6, -20, 34.6, 20 }, { -38.8, 9, -38.8, -8.5 }, { 30.2, 39.9, 29, 39.9 }, { 8.6, 53.7, 7.4, 53.7 },
                    { -28.3, 39.9, -31.2, 39.9 }
                },
                new double[,]
                {
                    { 45.4, -24, 45.4, 24 }, { 37.9, 49, 37.9, 51 }, { 37.9, -60, 37.9, -59 }, { -35.6, 8, -35.6, -8 },
                    { -34.9, -9.2, -34.9, -11.2 }, { -38.1, 51, -38.1, 49 }, { 8, 71.7, -8, 71.7 }, { -8, -117.7, 8, -117.7 },
                    { 16, -117, 18, -117 }, { 24, -110.7, 32, -110.7 }
                }
            },
            [KscBuilding.SpaceplaneHangar] = new[]
            {
                new double[,]
                {
                    { -9.6, 48.7, -26.9, 38.7 }, { -5.2, 51.7, -6.7, 50.8 }, { -23.7, 1.8, -20, -4.5 }, { 22.5, 26.7, 22, 27.6 },
                    { 13.7, 42, 13.2, 42.8 }
                },
                new double[,]
                {
                    { 2.3, 54.6, -51.8, 23.4 }, { -43.6, 7.4, -43.2, 6.8 }, { -34.7, -8, -34.4, -8.5 }, { -17, -38.7, -16.5, -39.6 },
                    { 39.2, -7.2, 38.7, -6.3 }, { 21.3, 23.9, 21, 24.4 }, { 12.8, 38.6, 12.2, 39.6 }
                },
                new double[,]
                {
                    { -4.2, 73.6, -61.5, 40.5 }, { 2.7, 78.5, 0.8, 77.4 }, { -67.5, 38, -69.2, 37 }, { 29, 77.5, 24.2, 74.7 },
                    { -77.8, 15.8, -85.9, 11.1 }, { -8.6, -51.4, 48.5, -18.4 }, { -15.5, -56.3, -13.9, -55.3 },
                    { 54.7, -15.7, 56.5, -14.7 }, { -48.2, -58.9, -38, -53 }, { -77.2, -13.8, -63.3, -37.8 },
                    { -62.8, -62, -60.8, -65.5 }, { 64.4, 35.9, 50.5, 60 }, { 63.6, 6.3, 61.8, 9.4 }
                }
            },
            [KscBuilding.TrackingStation] = new[]
            {
                new double[,]
                {
                    { -4.7, 15.8, -8.3, 14.2 }, { -15.9, -4.7, -14.3, -8.4 }, { 4.6, -15.6, 8.3, -14 }, { 15.5, 4.6, 13.9, 8.2 },
                    { -9.7, -16.3, 0.7, -16.3 }
                },
                new double[,]
                {
                    { 3.6, 32, -3.6, 32 }, { -26.8, 17.6, -28.7, 14.4 }, { -29.5, -12.9, -25.9, -19.1 }, { -1.9, -32, 1.9, -32 },
                    { 25.9, -19.1, 29.5, -12.9 }, { 28.7, 14.4, 26.8, 17.6 }
                },
                new double[,]
                {
                    { 3.6, 28, -3.6, 28 }, { -23, 15.5, -24.9, 12.2 }, { -26.1, -10.9, -22.5, -17.1 }, { -1.9, -27.7, 1.9, -27.7 },
                    { 22.5, -17.1, 26.1, -10.9 }, { 24.9, 12.2, 23, 15.5 }
                }
            },
            [KscBuilding.MissionControl] = new[]
            {
                new double[,]
                {
                    { 5.9, 13.3, 4.9, 13.3 }, { 2.1, 1.7, 3.1, 1.7 }, { 0.6, 8.2, 0.6, 7.2 }, { 10.5, 7.2, 10.5, 8.2 }
                },
                new double[,]
                {
                    { 6.2, 13.2, 4.4, 13.2 }, { 1.9, 1.6, 3, 1.6 }, { -5.8, 8, -5.8, 6.2 }, { 16.7, 6.8, 16.7, 8.6 }
                },
                new double[,]
                {
                    { 19, 14.3, 17, 14.3 }, { -17, 14.3, -19, 14.3 }, { -19, -19.2, -17, -19.2 }, { 17, -19.2, 19, -19.2 }
                }
            },
            [KscBuilding.AstronautComplex] = new[]
            {
                new double[,]
                {
                    { -8.9, 16.9, -7.5, 17.7 }, { -39.5, 6.5, -38.8, 6.9 }, { -23.4, 19.2, -22.7, 19.6 }, { -2.6, 31, -1.9, 31.5 },
                    { 16.4, 38.2, 17.2, 38.7 }, { -48.3, -2.7, -42.2, 0.8 }, { -35.2, 11.7, -27.9, 15.9 }, { 3.3, 33.3, 10.5, 37.5 },
                    { 23.8, 37.8, 29.3, 41 }, { -12.9, 38.6, -14.3, 37.8 }, { -23.7, 32.5, -25.2, 31.6 }, { -24.4, 43.6, -23, 44.5 }
                },
                new double[,]
                {
                    { -12.1, 22.5, -10.7, 23.3 }, { -46.1, -1.4, -45.5, -1.1 }, { -40, 6.5, -39.2, 7 }, { -32.6, 13.2, -32, 13.6 },
                    { -3, 31.3, -2.3, 31.7 }, { 6.1, 35.1, 9.6, 37.1 }, { 16, 38.5, 16.7, 38.9 }, { 26.3, 39.8, 27, 40.2 },
                    { -32, 39.8, -31.3, 40.2 }, { -24.3, 44.2, -23.6, 44.6 }, { -16.5, 48.6, -15.8, 49 }
                },
                new double[,]
                {
                    { -7.2, 7.4, -2.2, 10.3 }, { -29.6, 57.4, -34.8, 54.4 }
                }
            },
            [KscBuilding.Administration] = new[]
            {
                new double[,]
                {
                    { -4, -22.1, -4, -20.8 }
                },
                new double[,]
                {
                    { -4, -22.1, -4, -20.8 }, { 17.7, -7.4, 17.7, -6.3 }, { 6.8, -13, 7.8, -13 }
                },
                new double[,]
                {
                    { -3.9, -14.2, -3.9, -12.3 }, { -10.7, 22.7, -10.7, 24.5 }
                }
            },
            [KscBuilding.Research] = new[]
            {
                new double[,]
                {
                    { -99.5, 72.1, -99.5, 71.3 }, { -99.5, 58.6, -99.5, 57.8 }, { -99.5, 45, -99.5, 44.2 },
                    { -73.8, 44.4, -73.8, 45.2 }, { -73.8, 57.7, -73.8, 58.5 }, { -73.8, 71.2, -73.8, 72 }, { -90.2, 39.6, -84, 39.6 },
                    { -101.3, 11, -102.3, 11 }, { -95.4, 0, -95.4, 1.2 }
                },
                new double[,]
                {
                    { -119.5, 53.3, -119.5, 51.5 }, { -119.5, 45, -119.5, 43.2 }, { -73.8, 44.4, -73.8, 45.2 },
                    { -73.8, 57.7, -73.8, 58.5 }, { -73.8, 71.2, -73.8, 72 }, { -90.2, 39.6, -84, 39.6 }, { -101.3, 11, -102.3, 11 },
                    { -95.4, 0, -95.4, 1.2 }, { 6.7, 19.6, 2.6, 17.2 }, { -5.9, 12.5, -10, 10.1 }, { -10.9, 7.6, -7.3, 1.3 },
                    { -3.1, -12.1, -2.1, -13.7 }, { 21.7, -1.4, 10.5, 18 }, { -39.8, -20.1, -50.1, -26.1 },
                    { -49.5, -42.5, -56.5, -46.5 }, { -53.2, -58, -52.3, -59.6 }, { -38.9, -64.3, -37.4, -63.4 },
                    { -25.2, -43.8, -30.6, -34.5 }, { -32, -24, -32.9, -22.4 }
                },
                new double[,]
                {
                    { -21.3, 103, -23.8, 103 }, { -79, 52, -77.2, 52 }, { -67.1, 40, -65.2, 40 }, { -154, 52, -152.3, 52 },
                    { -142, 40, -140.3, 40 }, { -152.5, 80, -154.2, 80 }, { -51.5, -49.7, -51.5, -48 }, { -51.5, -37.7, -51.5, -35.9 },
                    { -92, -45.5, -91.2, -47 }, { -86, -55.9, -85.1, -57.5 }, { 104.6, 59.1, 103.8, 60.4 },
                    { -54.4, -111.2, -56.1, -111.2 }, { -55.9, -134.5, -54.2, -134.5 }, { 26, -35.3, 29, -35.3 },
                    { 73.5, 22.9, 77.6, 15.7 }, { -12.3, 11.1, -11.3, 9.5 }
                }
            }
        };

        public static IEnumerable<KscBuilding> Buildings => Doors.Keys;

        public static double[,] Of(KscBuilding building, int level) => Doors[building][Math.Max(0, Math.Min(level, Doors[building].Length - 1))];

        public static WayToDoor Nearest(KscBuilding building, int level, double x, double z)
        {
            var doors = Of(building, level);
            var nearest = new WayToDoor { X = double.PositiveInfinity };
            for (var i = 0; i < doors.GetLength(0); i++)
            {
                double alongX = doors[i, 2] - doors[i, 0], alongZ = doors[i, 3] - doors[i, 1];
                var part = ((x - doors[i, 0]) * alongX + (z - doors[i, 1]) * alongZ) / (alongX * alongX + alongZ * alongZ);
                part = Math.Max(0, Math.Min(1, part));
                var way = new WayToDoor { X = doors[i, 0] + part * alongX - x, Z = doors[i, 1] + part * alongZ - z };
                if (way.Meters < nearest.Meters) nearest = way;
            }
            return nearest;
        }
    }
}
