using System;
using System.Threading.Tasks;
using Windows.Foundation;

namespace TopBar
{
    // Turns a Windows async operation into a Task (the built-in adapter needs the Windows SDK).
    static class Await
    {
        public static Task<T> AsTask<T>(this IAsyncOperation<T> operation)
        {
            var done = new TaskCompletionSource<T>();
            operation.Completed = (op, status) =>
            {
                if (status == AsyncStatus.Completed) done.TrySetResult(op.GetResults());
                else if (status == AsyncStatus.Error) done.TrySetException(op.ErrorCode);
                else done.TrySetCanceled();
            };
            return done.Task;
        }
    }
}
