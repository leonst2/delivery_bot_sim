using UnityEngine;

namespace DeliveryBot.Drive
{
    /// <summary>
    /// Mass properties of the robot body with a payload in the cargo bay. The URDF importer stores the base_link
    /// centre of mass and diagonal inertia in <c>UrdfInertial</c> but not its mass, so the caller passes the URDF
    /// numbers in every time. Configure then never accumulates payload on top of an earlier run. All vectors are in
    /// the link frame in ROS FLU (x forward, y left, z up); the caller converts the result to Unity RUF.
    /// </summary>
    public static class PayloadMass
    {
        /// <summary>
        /// Payload box, in the base_link frame (FLU). Reference: the URDF body collision box, 0.66 x 0.54 x 0.346 m
        /// centred at (0.245, 0, 0.348) m in delivery_bot.urdf. The payload is treated as a uniform box that fills it.
        /// </summary>
        public static readonly Vector3 CargoCenter = new Vector3(0.245f, 0f, 0.348f);
        public static readonly Vector3 CargoSize = new Vector3(0.66f, 0.54f, 0.346f);

        /// <summary>Combined mass properties about the combined centre of mass.</summary>
        public struct Result
        {
            public float Mass;
            public Vector3 CenterOfMass;
            /// <summary>Ixx, Iyy, Izz.</summary>
            public Vector3 Diagonal;
            /// <summary>Ixy, Ixz, Iyz (products of inertia, URDF sign convention, -sum(m*x*y) etc.). Zero for symmetric loads.</summary>
            public Vector3 Products;
        }

        /// <summary>
        /// Adds a uniform box payload of <paramref name="payloadMass"/> kg to a body with the given mass, centre of
        /// mass and diagonal inertia (about its own centre of mass). Parallel-axis theorem. A payload of 0 kg (or
        /// less) returns the base values unchanged.
        /// </summary>
        public static Result Combine(float baseMass, Vector3 baseCenterOfMass, Vector3 baseInertiaDiagonal,
            float payloadMass, Vector3 boxCenter, Vector3 boxSize)
        {
            if (payloadMass <= 0f)
            {
                return new Result
                {
                    Mass = baseMass,
                    CenterOfMass = baseCenterOfMass,
                    Diagonal = baseInertiaDiagonal,
                    Products = Vector3.zero
                };
            }

            float total = baseMass + payloadMass;
            Vector3 com = (baseMass * baseCenterOfMass + payloadMass * boxCenter) / total;

            float k = payloadMass / 12f;
            Vector3 boxDiagonal = new Vector3(
                k * (boxSize.y * boxSize.y + boxSize.z * boxSize.z),
                k * (boxSize.x * boxSize.x + boxSize.z * boxSize.z),
                k * (boxSize.x * boxSize.x + boxSize.y * boxSize.y));

            Vector3 diagonal = Vector3.zero;
            Vector3 products = Vector3.zero;
            Accumulate(baseMass, baseCenterOfMass - com, baseInertiaDiagonal, ref diagonal, ref products);
            Accumulate(payloadMass, boxCenter - com, boxDiagonal, ref diagonal, ref products);

            return new Result { Mass = total, CenterOfMass = com, Diagonal = diagonal, Products = products };
        }

        /// <summary>Adds one body's own diagonal inertia and its parallel-axis term for offset d.</summary>
        private static void Accumulate(float m, Vector3 d, Vector3 own, ref Vector3 diagonal, ref Vector3 products)
        {
            diagonal.x += own.x + m * (d.y * d.y + d.z * d.z);
            diagonal.y += own.y + m * (d.x * d.x + d.z * d.z);
            diagonal.z += own.z + m * (d.x * d.x + d.y * d.y);
            products.x -= m * d.x * d.y;
            products.y -= m * d.x * d.z;
            products.z -= m * d.y * d.z;
        }
    }
}
