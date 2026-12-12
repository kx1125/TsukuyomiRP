using UnityEngine.Rendering.RenderGraphModule;

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule.Util;

namespace Tsukuyomi.Rendering
{
    /// <summary>
    /// Helper class to handle texture resolution and binding for Tsukuyomi passes.
    /// </summary>
    public static class PassRecorder
    {
        public static TextureHandle ColorAttachment(IRasterRenderGraphBuilder builder, TextureHandle handle,
            int index = 0, AccessFlags access = AccessFlags.Write)
        {
            if (handle.IsValid()) builder.SetRenderAttachment(handle, index, access);
            return handle;
        }

        public static TextureHandle DepthAttachment(IRasterRenderGraphBuilder builder, TextureHandle handle,
            AccessFlags access = AccessFlags.ReadWrite)
        {
            if (handle.IsValid()) builder.SetRenderAttachmentDepth(handle, access);
            return handle;
        }

        /// <summary>
        /// Resolves a TextureSlot into a TextureHandle from FrameResources or by creating it in RenderGraph.
        /// </summary>
        public static TextureHandle ResolveTexture(
            RenderGraph rg,
            in TextureSlot slot,
            FrameResources frameResources)
        {
            if (slot.Access == ResourceAccess.Read || slot.RequiresIntermediateColor)
                return frameResources.ResolveRead(slot);
            if (slot.IsBuiltin)
            {
                return frameResources.GetBuiltin(slot.Builtin);
            }
            else if (slot.CustomDesc.HasValue)
            {
                return frameResources.GetOrCreate(rg, slot.Name, slot.CustomDesc.Value);
            }

            return TextureHandle.nullHandle;
        }

        public static BufferHandle ResolveBuffer(
            RenderGraph rg,
            in BufferSlot slot,
            FrameResources frameResources)
        {
            if (slot.Access == ResourceAccess.Read)
                return frameResources.GetBuffer(slot.Name, slot.CustomDesc);
            if (slot.CustomDesc.HasValue)
            {
                return frameResources.GetOrCreate(rg, slot.Name, slot.CustomDesc.Value);
            }

            return BufferHandle.nullHandle;
        }

        public static TextureHandle CreateTextureLike(
            RenderGraph rg,
            TextureHandle source,
            string name,
            bool clearBuffer = false)
        {
            if (!source.IsValid())
                return TextureHandle.nullHandle;

            var desc = rg.GetTextureDesc(source);
            desc.name = name;
            desc.clearBuffer = clearBuffer;
            return rg.CreateTexture(desc);
        }

        /// <summary>
        /// Binds a texture to the RenderGraph builder based on access requirements.
        /// </summary>
        public static void BindTexture(
            IRasterRenderGraphBuilder builder,
            TextureHandle handle,
            in TextureSlot slot,
            ref int attachmentIndex)
        {
            if (!handle.IsValid()) return;

            AccessFlags flags = ToAccessFlags(slot.Access);

            if (slot.IsDepthAttachment)
            {
                builder.SetRenderAttachmentDepth(handle, flags);
            }
            else if (slot.IsAttachment)
            {
                builder.SetRenderAttachment(handle, attachmentIndex, flags);
                attachmentIndex++;
            }
            else
            {
                builder.UseTexture(handle, flags);
            }
        }

        public static void BindTexture(
            IUnsafeRenderGraphBuilder builder,
            TextureHandle handle,
            in TextureSlot slot,
            ref int attachmentIndex)
        {
            if (!handle.IsValid()) return;

            AccessFlags flags = ToAccessFlags(slot.Access);

            // Unsafe passes own their render targets; this declares the dependency only.
            builder.UseTexture(handle, flags);
        }

        public static void BindTexture(
            IComputeRenderGraphBuilder builder,
            TextureHandle handle,
            in TextureSlot slot)
        {
            if (!handle.IsValid()) return;
            builder.UseTexture(handle, ToAccessFlags(slot.Access));
        }

        public static void BindBuffer(
            IBaseRenderGraphBuilder builder,
            BufferHandle handle,
            in BufferSlot slot)
        {
            if (!handle.IsValid()) return;
            builder.UseBuffer(handle, ToAccessFlags(slot.Access));
        }

        public static void BindRendererList(
            IBaseRenderGraphBuilder builder,
            RendererListHandle handle)
        {
            if (!handle.IsValid()) return;
            builder.UseRendererList(handle);
        }

        public static void SwapActiveColor(FrameResources resources, TextureHandle handle)
        {
            if (handle.IsValid())
                resources.SetActiveColor(handle);
        }

        /// <summary>Add a complete blit pass. Call only when no other pass builder is open.</summary>
        public static void AddBlitAndSwapColorPass(
            RenderGraph renderGraph,
            FrameResources resources,
            TextureHandle source,
            TextureHandle destination,
            Material material,
            int passIndex,
            string passName)
        {
            if (resources.IsActiveTargetBackBuffer)
                throw new System.InvalidOperationException("Blit and color replacement require an intermediate camera target.");
            var parameters = new RenderGraphUtils.BlitMaterialParameters(source, destination, material, passIndex);
            renderGraph.AddBlitPass(parameters, passName: passName);
            SwapActiveColor(resources, destination);
        }

        public static AccessFlags ToAccessFlags(ResourceAccess access)
        {
            return access switch
            {
                ResourceAccess.Read => AccessFlags.Read,
                ResourceAccess.Write => AccessFlags.Write,
                ResourceAccess.ReadWrite => AccessFlags.ReadWrite,
                _ => AccessFlags.None
            };
        }
    }
}
