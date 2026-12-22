using Grpc.Core;
using Grpc.Core.Interceptors;
using System;
using Viam.Core.Grpc;

namespace Viam.Core
{
    public abstract class ViamChannel(string remote) : ChannelBase(remote), IDisposable
    {
        protected abstract CallInvoker GetCallInvoker();
        public abstract void Dispose();

        public override CallInvoker CreateCallInvoker() =>
            GetCallInvoker().Intercept(new ViamClientHeaderInterceptor());

        /// <summary>
        /// The channel's call invoker without the SDK's standard interceptors, for channels that wrap other channels.
        /// </summary>
        internal CallInvoker CreateRawCallInvoker() => GetCallInvoker();

        public override string ToString() => Target;
    }
}
