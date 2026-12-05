using System;
using System.Text;
using GOILauncher.Multiplayer.Unity.Models;
using UnityEngine;

namespace GOILauncher.Multiplayer.Unity.Skin
{
    /// <summary>
    /// 皮肤外观落到「材质」这一层的平台与运行时差异都收在这里。上面各层只谈「这个槽位的贴图和金度是什么」，
    /// 具体怎么写进材质——shader 浮点属性 <c>_Goldness</c> 还是 Substance 的 procedural input——只此一处知道。
    /// </summary>
    /// <remarks>
    /// 罐子金度按材质实际能力分发（优先 shader 属性，再兜底 Substance），不硬耦合特定 Modpack（见 docs/agent/game-runtime.md 的 Pot Skin）：
    /// <list type="bullet">
    /// <item>带 <see cref="GameConstants.GoldnessProperty"/>（<c>_Goldness</c>）的材质：涵盖 PC 原版材质以及
    /// Android MGC 经 <c>GoldPotFix</c> 原地替换成 <c>Custom/PotBlend</c> shader 的罐子材质。
    /// 注意 MGC 是原地改写 <c>SettingsManager.potMat</c>，其 C# 类型仍是 <c>ProceduralMaterial</c>，
    /// 因此必须先检查 <c>HasProperty("_Goldness")</c> 再回退到 <c>ProceduralMaterial</c>；
    /// 在 Android 的 <c>Custom/PotBlend</c> 上 <c>_Goldness</c> 会把 <c>_MainTex</c> 混成 <c>_MainTexGold</c>，
    /// 贴自定义皮肤时必须把 <c>_Goldness</c> 归零以免盖掉皮肤。</item>
    /// <item>无 <c>_Goldness</c> 的 Android <c>ProceduralMaterial</c>（原版 Android 或未加载 <c>potblend.unity3d</c> 的 MGC）：
    /// 金度是 procedural input <see cref="GameConstants.GoldnessProceduralInput"/>（<c>Goldness</c>，无下划线），
    /// 靠 <c>SetProceduralFloat</c> + <c>RebuildTextures</c> 把金色烘进生成贴图。
    /// 还有一条容易踩的：<c>RebuildTextures</c> 只重写生成贴图的像素，**不会把结果重新绑回
    /// <c>mainTexture</c>**，所以写金度前必须先把槽位指回 <c>GetGeneratedTextures()[0]</c>，
    /// 否则槽位上挂的是别的静态贴图，金色烘出来也没人显示（详见 <see cref="ApplyTo"/>）。</item>
    /// </list>
    /// 身体（Diogenes）等非罐子部件既没有 <c>_Goldness</c> 也不是 <c>ProceduralMaterial</c>，
    /// 两条路都天然把金度当空操作，所以本类对所有槽位通用，调用方不需要区分部件。
    /// </remarks>
    public static class SkinMaterial
    {
        /// <summary>金度在这个差值以内就认为「没变」，省掉一次 substance 重烘。</summary>
        private const float GoldnessEpsilon = 0.0001f;

        /// <summary>
        /// 读出材质当前的金度。优先读 shader 属性 <c>_Goldness</c>（覆盖 PC 与 Android MGC 的
        /// <c>Custom/PotBlend</c>），没有再在 Android 上回退到 Substance <c>ProceduralMaterial</c>；
        /// 两者皆无（如身体）返回 0，让金度对这些槽位天然惰性。
        /// 读本地皮肤走 <c>sharedMaterial</c>，避免触发本地材质实例化破坏皮肤 Mod 引用。
        /// </summary>
        public static float ReadGoldness(Material material)
        {
            if (material == null)
            {
                return 0f;
            }

            if (material.HasProperty(GameConstants.GoldnessProperty))
            {
                return material.GetFloat(GameConstants.GoldnessProperty);
            }

#if ANDROID
            // ProceduralMaterial 在 Unity 2018.1 起被标记过时，但原版 Android（或无 potblend.unity3d
            // 的环境）仍使用 Substance 材质，弃用告警在这里无法避免也不该修，压掉即可。
#pragma warning disable 0618
            var procedural = material as ProceduralMaterial;
            if (procedural != null)
            {
                return procedural.GetProceduralFloat(GameConstants.GoldnessProceduralInput);
            }
#pragma warning restore 0618
#endif
            return 0f;
        }

        /// <summary>
        /// 若外部 Mod（如 Android MGC 的 <c>GoldPotFix</c>）在远端材质副本克隆之后才原地升级了本地罐子的
        /// shader（从无 <c>_Goldness</c> 升级到带 <c>_Goldness</c> 的 <c>Custom/PotBlend</c>），把目标副本同步
        /// 到新 shader 与配套属性（如 <c>_MainTexGold</c> / 法线 / 金属度贴图）。
        /// 调用方随后应立即调用 <see cref="ApplyTo"/> 写入该远端实例自己的贴图与金度，避免沿用源材质上的本地外观。
        /// </summary>
        public static bool SyncShaderIfUpgraded(Material target, Material source)
        {
            if (target == null || source == null || ReferenceEquals(target, source))
            {
                return false;
            }

            if (target.HasProperty(GameConstants.GoldnessProperty) ||
                !source.HasProperty(GameConstants.GoldnessProperty))
            {
                return false;
            }

            target.shader = source.shader;
            target.CopyPropertiesFromMaterial(source);
            return true;
        }

        /// <summary>
        /// 把贴图和金度落到材质上。<paramref name="texture"/> 为 null 表示不改贴图。
        /// <paramref name="hasCustomSkin"/> 表示本次实际渲染的是不是自定义皮肤贴图——
        /// 为 false 时 <paramref name="texture"/> 是调用方递进来的原版基线（在原版 Android Substance
        /// 分支上会被忽略，改由 substance 按金度现生成；在带 <c>_Goldness</c> 的 shader 分支上会写入
        /// <c>_MainTex</c> 并按 <paramref name="goldness"/> 混合）。
        /// 写远端实例时传的是 <c>renderer.material</c>（每个实例自己那份副本），绝不是 <c>sharedMaterial</c>。
        /// </summary>
        public static void ApplyTo(Material material, Texture2D texture, float goldness, bool hasCustomSkin)
        {
            if (material == null)
            {
                return;
            }

            if (material.HasProperty(GameConstants.GoldnessProperty))
            {
                if (texture != null)
                {
                    material.mainTexture = texture;
                }
#if ANDROID
                // MGC 的 Custom/PotBlend 会按 _Goldness 把 _MainTex 混向 _MainTexGold：
                // 贴自定义皮肤时必须把 _Goldness 归零，否则本地金罐克隆残留或原版 Android 对端传来的
                // Goldness 会把自定义皮肤盖成金罐。
                material.SetFloat(GameConstants.GoldnessProperty, hasCustomSkin ? 0f : goldness);
#else
                material.SetFloat(GameConstants.GoldnessProperty, goldness);
#endif
                return;
            }

#if ANDROID
            // ProceduralMaterial 弃用告警在 Android 上无法避免（见 ReadGoldness 的说明），压掉。
#pragma warning disable 0618
            var procedural = material as ProceduralMaterial;
            if (procedural != null)
            {
                if (hasCustomSkin)
                {
                    // 自定义皮肤：压上贴图就完事。Substance 上金度是烘进贴图的，皮肤一压上就看不见了，
                    // 所以这里连金度都不设——设了也没有任何可见效果。
                    if (texture != null)
                    {
                        procedural.mainTexture = texture;
                    }
                    return;
                }

                // 没有自定义皮肤：原版罐子由 substance 按金度现生成。
                //
                // 关键一步是把槽位指回 substance 自己的 basecolor 输出。重烘改的是生成贴图的像素，
                // 不会把结果重新绑回 _MainTex；槽位一旦被任何静态贴图（比如内嵌的原版黑罐 PNG）
                // 占着，金色烘出来也没人显示——这正是金罐在原版安卓上「不生效」的原因。
                // 实测输出顺序是 basecolor / normal / metallic，_MainTex 用的就是第一张
                // （本地原件 mainIsGenerated=True 且等于 generated[0]）。
                var generated = procedural.GetGeneratedTextures();
                if (generated != null && generated.Length > 0)
                {
                    procedural.mainTexture = generated[0];
                }

                // 金度没变就不必再烘：重烘是让 Substance 把生成器重跑一遍，不便宜。
                // 槽位上面已经无条件指回生成贴图了，跳过重烘只是省掉这次重跑。
                var current = procedural.GetProceduralFloat(GameConstants.GoldnessProceduralInput);
                if (Mathf.Abs(current - goldness) > GoldnessEpsilon)
                {
                    procedural.SetProceduralFloat(GameConstants.GoldnessProceduralInput, goldness);
                    // 异步重烘：排进 Substance 帧末队列，不阻塞主线程。
                    procedural.RebuildTextures();
                }
                return;
            }
#pragma warning restore 0618
#endif

            // 身体等非罐子普通材质：只有贴图，没有金度。
            if (texture != null)
            {
                material.mainTexture = texture;
            }
        }

        /// <summary>
        /// 诊断用：把这个材质「金度是怎么落的」摊成一行文本，只读不改。
        /// 用来在真机上回答四件事：shader 是什么以及有没有 <c>_Goldness</c>、材质是不是
        /// <c>ProceduralMaterial</c>、<c>_MainTex</c> 现在指向哪张图、以及 substance 生成贴图
        /// 是否和其他材质共用（比对文本里的 #实例ID 即可）。
        /// 整段包在 try 里：探针本身绝不能影响玩法。
        /// </summary>
        public static string Describe(Material material)
        {
            if (material == null)
            {
                return "material=null";
            }

            try
            {
                var text = new StringBuilder();
                text.Append("mat=").Append(material.name);
                text.Append("#").Append(material.GetInstanceID());
                text.Append("[").Append(material.GetType().Name).Append("]");
                text.Append(" shader=").Append(material.shader != null ? material.shader.name : "(null)");
                text.Append(" hasGoldnessProp=").Append(material.HasProperty(GameConstants.GoldnessProperty));
                text.Append(" mainTex=").Append(DescribeTexture(material.mainTexture));

#if ANDROID
#pragma warning disable 0618
                var procedural = material as ProceduralMaterial;
                if (procedural == null)
                {
                    text.Append(" procedural=no");
                }
                else
                {
                    text.Append(" procedural=yes");
                    var generated = procedural.GetGeneratedTextures();
                    text.Append(" generated=");
                    if (generated == null)
                    {
                        text.Append("null");
                    }
                    else
                    {
                        text.Append(generated.Length).Append("[");
                        for (var i = 0; i < generated.Length; i++)
                        {
                            if (i > 0) text.Append(",");
                            text.Append(DescribeTexture(generated[i]));
                        }
                        text.Append("]");
                        text.Append(" mainIsGenerated=").Append(
                            IndexOfGenerated(generated, procedural.mainTexture) >= 0);
                    }
                }
#pragma warning restore 0618
#endif
                text.Append(" goldness=").Append(ReadGoldness(material));
                return text.ToString();
            }
            catch (Exception ex)
            {
                return "describe-failed: " + ex.Message;
            }
        }

        private static string DescribeTexture(Texture texture)
        {
            if (texture == null)
            {
                return "null";
            }
            return texture.name + "#" + texture.GetInstanceID() + "[" + texture.GetType().Name + "]";
        }

#if ANDROID
        private static int IndexOfGenerated(Texture[] generated, Texture candidate)
        {
            if (generated == null || candidate == null)
            {
                return -1;
            }
            for (var i = 0; i < generated.Length; i++)
            {
                if (ReferenceEquals(generated[i], candidate))
                {
                    return i;
                }
            }
            return -1;
        }
#endif
    }
}
