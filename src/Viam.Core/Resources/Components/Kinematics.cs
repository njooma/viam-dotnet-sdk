using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using Viam.Common.V1;

namespace Viam.Core.Resources.Components
{
    /// <summary>
    /// The kinematics of an arm, gantry or gripper, as returned by <c>GetKinematics</c>.
    /// </summary>
    /// <param name="Format">The format of <paramref name="KinematicsData"/>: URDF or Viam's SVA format.</param>
    /// <param name="KinematicsData">The contents of the kinematics file.</param>
    /// <param name="MeshesByUrdfFilepath">The meshes the kinematics file refers to, keyed by their URDF file path.</param>
    /// <param name="Model">
    /// The structured kinematic model (links, joints, output frames and properties), if the resource provides one.
    /// </param>
    public record Kinematics(
        KinematicsFileFormat Format,
        ByteString KinematicsData,
        IReadOnlyDictionary<string, Mesh> MeshesByUrdfFilepath,
        KinematicModel? Model = null)
    {
        /// <summary>
        /// Kinematics made of a kinematics file alone, with no meshes or model.
        /// </summary>
        public Kinematics(KinematicsFileFormat format, ByteString kinematicsData)
            : this(format, kinematicsData, new Dictionary<string, Mesh>())
        {
        }

        // The kinematics file fields are deprecated in favor of the model, but resources and machines that predate
        // the model still use them, so they are still passed along, as the Python SDK does.
#pragma warning disable CS0612
        internal static Kinematics FromProto(GetKinematicsResponse response) =>
            new(response.Format, response.KinematicsData,
                response.MeshesByUrdfFilepath.ToDictionary(kv => kv.Key, kv => kv.Value), response.Model);

        internal GetKinematicsResponse ToProto()
        {
            var response = new GetKinematicsResponse { Format = Format, KinematicsData = KinematicsData, Model = Model };
            foreach (var (path, mesh) in MeshesByUrdfFilepath)
                response.MeshesByUrdfFilepath.Add(path, mesh);
            return response;
        }
#pragma warning restore CS0612

        /// <summary>
        /// The <see cref="Model"/>, or an error if the resource sent only the kinematics file.
        /// </summary>
        internal KinematicModel RequireModel(string resourceName) =>
            Model ?? throw new NotSupportedException(
                $"{resourceName} sent no kinematic model, only the kinematics file that GetKinematics returns");
    }
}
