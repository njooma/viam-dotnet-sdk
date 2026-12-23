using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.Collections;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;

namespace Viam.Core.Resources.Components.Sensor
{
    public interface ISensor : IComponentBase
    {
        public ValueTask<MapField<string, Value>> GetReadings(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the geometries of the sensor in its current configuration, in its own reference frame. Sensors that
        /// don't report geometries throw <see cref="NotSupportedException"/>.
        /// </summary>
        ValueTask<Geometry[]> GetGeometries(Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException($"sensor {ResourceName.Name} does not support GetGeometries");
    }

    public interface ISensorClient : ISensor;
}