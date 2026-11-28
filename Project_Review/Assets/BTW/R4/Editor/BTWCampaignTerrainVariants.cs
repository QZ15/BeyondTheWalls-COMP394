using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

// These three chapters paint their terrain without packed material masks. Four unused
// mask textures in a WebGL fragment variant can exceed the 16-sampler limit.
internal sealed class BTWCampaignTerrainVariants : IPreprocessShaders
{
    internal static bool OmitUnusedMasks;
    public int callbackOrder => 10;
    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
    {
        if (!OmitUnusedMasks || shader.name != "Universal Render Pipeline/Terrain/Lit") return;
        var mask = new ShaderKeyword(shader, "_MASKMAP");
        for (int i = variants.Count - 1; i >= 0; --i)
            if (variants[i].shaderKeywordSet.IsEnabled(mask)) variants.RemoveAt(i);
    }
}
