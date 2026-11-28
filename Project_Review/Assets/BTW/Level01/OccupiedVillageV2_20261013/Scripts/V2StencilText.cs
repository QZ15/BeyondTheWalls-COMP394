using UnityEngine;
[ExecuteAlways,RequireComponent(typeof(TextMesh))]
public sealed class V2StencilText:MonoBehaviour{
 TextMesh text;Renderer drawing;MaterialPropertyBlock block;
 void OnEnable(){text=GetComponent<TextMesh>();drawing=GetComponent<Renderer>();Request();Font.textureRebuilt+=Changed;}
 void OnDisable(){Font.textureRebuilt-=Changed;}
 void OnValidate(){text=GetComponent<TextMesh>();drawing=GetComponent<Renderer>();Request();}
 void Request(){if(!text||!text.font||!drawing)return;text.font.RequestCharactersInTexture(text.text,text.fontSize,text.fontStyle);Apply();}
 void Changed(Font font){if(text&&text.font==font)Apply();}
 void Apply(){if(!drawing||!text||!text.font)return;if(block==null)block=new MaterialPropertyBlock();drawing.GetPropertyBlock(block);block.SetTexture("_BaseMap",text.font.material.mainTexture);block.SetColor("_BaseColor",text.color);drawing.SetPropertyBlock(block);}
}

