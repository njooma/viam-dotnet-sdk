namespace Viam.ModularResources.Test
{
    public class ExceptionToStatusInterceptorTests
    {
        [TestCase(typeof(NotImplementedException), Grpc.Core.StatusCode.Unimplemented)]
        [TestCase(typeof(ArgumentException), Grpc.Core.StatusCode.InvalidArgument)]
        [TestCase(typeof(ArgumentNullException), Grpc.Core.StatusCode.InvalidArgument)]
        [TestCase(typeof(TimeoutException), Grpc.Core.StatusCode.DeadlineExceeded)]
        [TestCase(typeof(InvalidOperationException), Grpc.Core.StatusCode.FailedPrecondition)]
        [TestCase(typeof(Exception), Grpc.Core.StatusCode.Unknown)]
        public void MapsExceptionTypes(Type exceptionType, Grpc.Core.StatusCode expected)
        {
            var ex = (Exception)Activator.CreateInstance(exceptionType)!;
            Assert.That(GrpcServices.ExceptionToStatusInterceptor.ToStatusCode(ex, callCancelled: false), Is.EqualTo(expected));
        }

        [Test]
        public void MapsViamExceptions()
        {
            Assert.That(GrpcServices.ExceptionToStatusInterceptor.ToStatusCode(new ValidationException("a", "b"), false),
                Is.EqualTo(Grpc.Core.StatusCode.InvalidArgument));
            Assert.That(GrpcServices.ExceptionToStatusInterceptor.ToStatusCode(new Viam.Core.ResourceNotFoundException("x"), false),
                Is.EqualTo(Grpc.Core.StatusCode.NotFound));
        }

        [Test]
        public void CancellationOnlyMapsToCancelledWhenTheCallWasCancelled()
        {
            Assert.That(GrpcServices.ExceptionToStatusInterceptor.ToStatusCode(new OperationCanceledException(), true),
                Is.EqualTo(Grpc.Core.StatusCode.Cancelled));
            Assert.That(GrpcServices.ExceptionToStatusInterceptor.ToStatusCode(new OperationCanceledException(), false),
                Is.EqualTo(Grpc.Core.StatusCode.Unknown));
        }
    }
}
