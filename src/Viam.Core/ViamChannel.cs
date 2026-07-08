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

        public override string ToString() => Target;
    }
}
