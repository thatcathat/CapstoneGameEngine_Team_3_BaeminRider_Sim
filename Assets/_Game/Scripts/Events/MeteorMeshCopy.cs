using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Copies the large readable terrain buffers on a worker; the original mesh is never written to.
    // The owner also calls Dispose on cancellation, even if Unity stops the nested coroutine without disposing it.
    internal sealed class MeteorMeshCopy : IDisposable
    {
        private struct CopyJob : IJob
        {
            [ReadOnly] public NativeArray<byte> source;
            public NativeArray<byte> destination;
            public void Execute() => destination.CopyFrom(source);
        }

        private Mesh.MeshDataArray readData, writeData;
        private bool hasRead, hasWrite, scheduled;
        private JobHandle handle;

        public IEnumerator Copy(Mesh source, Mesh destination, MeteorPreparationBudget budget)
        {
            try
            {
                if (budget.Exhausted) yield return null;
                readData = Mesh.AcquireReadOnlyMeshData(source);
                hasRead = true;
                writeData = Mesh.AllocateWritableMeshData(1);
                hasWrite = true;
                var input = readData[0];
                var output = writeData[0];
                output.SetVertexBufferParams(source.vertexCount, source.GetVertexAttributes());
                var indices = input.GetIndexData<byte>();
                output.SetIndexBufferParams(indices.Length / (source.indexFormat == IndexFormat.UInt32 ? 4 : 2), source.indexFormat);
                output.subMeshCount = source.subMeshCount;
                const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
                for (int i = 0; i < source.subMeshCount; i++) output.SetSubMesh(i, source.GetSubMesh(i), flags);

                // Capture all views before scheduling: MeshData shares safety handles across its streams.
                var jobs = new List<CopyJob>(source.vertexBufferCount + 1);
                for (int i = 0; i < source.vertexBufferCount; i++)
                    jobs.Add(new CopyJob { source = input.GetVertexData<byte>(i), destination = output.GetVertexData<byte>(i) });
                jobs.Add(new CopyJob { source = indices, destination = output.GetIndexData<byte>() });
                handle = default;
                foreach (var job in jobs)
                {
                    handle = job.Schedule(handle);
                    scheduled = true;
                }
                JobHandle.ScheduleBatchedJobs();
                while (!handle.IsCompleted) yield return null;
                handle.Complete();
                scheduled = false;
                if (budget.Exhausted) yield return null;
                Mesh.ApplyAndDisposeWritableMeshData(writeData, destination, flags);
                hasWrite = false;
                destination.bounds = source.bounds;
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            try { if (scheduled) handle.Complete(); }
            finally
            {
                scheduled = false;
                try { if (hasWrite) writeData.Dispose(); }
                finally
                {
                    hasWrite = false;
                    if (hasRead) { readData.Dispose(); hasRead = false; }
                }
            }
        }
    }
}
