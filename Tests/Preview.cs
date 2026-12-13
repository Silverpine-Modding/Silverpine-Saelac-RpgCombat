using System.IO;
using System.Linq;
using UnityEngine;

namespace SilverpineRpgCombat.Checks;

internal static class Preview
{
    internal static void Capture(string path)
    {
        Canvas canvas=GameObject.Find("RPG combat").GetComponent<Canvas>();
        var objects=canvas.GetComponentsInChildren<Transform>(true);
        int[] layers=objects.Select(t=>t.gameObject.layer).ToArray();
        var camera=new GameObject("Battle preview camera").AddComponent<Camera>();
        var rt=RenderTexture.GetTemporary(1280,720,24);
        var pixels=new Texture2D(1280,720,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try
        {
            camera.enabled=false; camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.cullingMask=1<<30;camera.targetTexture=rt;
            foreach(var t in objects) t.gameObject.layer=30;
            canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=3;
            Canvas.ForceUpdateCanvases();camera.Render(); RenderTexture.active=rt;
            pixels.ReadPixels(new Rect(0,0,1280,720),0,0);pixels.Apply();
            File.WriteAllBytes(path,pixels.EncodeToPNG());
        }
        finally
        {
            canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.worldCamera=null;
            for (int i=0;i<objects.Length;i++) objects[i].gameObject.layer=layers[i];
            camera.targetTexture=null;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(pixels);Object.Destroy(camera.gameObject);
        }
    }
}
