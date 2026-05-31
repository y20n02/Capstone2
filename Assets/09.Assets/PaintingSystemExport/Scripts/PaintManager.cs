using UnityEngine;
using UnityEngine.Rendering;

public class PaintManager : Singleton<PaintManager>{

    public Shader texturePaint;
    public Shader extendIslands;
    public Texture2D brushTexture;

    int prepareUVID = Shader.PropertyToID("_PrepareUV");
    int positionID = Shader.PropertyToID("_PainterPosition");
    int painterUVID = Shader.PropertyToID("_PainterUV");
    int hardnessID = Shader.PropertyToID("_Hardness");
    int strengthID = Shader.PropertyToID("_Strength");
    int radiusID = Shader.PropertyToID("_Radius");
    int colorID = Shader.PropertyToID("_PainterColor");
    int textureID = Shader.PropertyToID("_MainTex");
    int brushTextureID = Shader.PropertyToID("_BrushTex");
    int useBrushID = Shader.PropertyToID("_UseBrush");
    int uvOffsetID = Shader.PropertyToID("_OffsetUV");
    int uvIslandsID = Shader.PropertyToID("_UVIslands");

    Material paintMaterial;
    Material extendMaterial;

    CommandBuffer command;

    public override void Awake(){
        base.Awake();
        
        paintMaterial = new Material(texturePaint);
        extendMaterial = new Material(extendIslands);
        if (brushTexture == null)
            brushTexture = CreateDefaultBrushTexture();

        paintMaterial.SetTexture(brushTextureID, brushTexture);
        command = new CommandBuffer();
        command.name = "CommmandBuffer - " + gameObject.name;
    }

    public void initTextures(Paintable paintable){
        RenderTexture mask = paintable.getMask();
        RenderTexture uvIslands = paintable.getUVIslands();
        RenderTexture extend = paintable.getExtend();
        RenderTexture support = paintable.getSupport();
        Renderer rend = paintable.getRenderer();

        command.SetRenderTarget(mask);
        command.ClearRenderTarget(false, true, Color.clear);
        command.SetRenderTarget(extend);
        command.ClearRenderTarget(false, true, Color.clear);
        command.SetRenderTarget(support);
        command.ClearRenderTarget(false, true, Color.clear);

        paintMaterial.SetFloat(prepareUVID, 1);
        paintMaterial.SetFloat(useBrushID, 0);
        command.SetRenderTarget(uvIslands);
        command.DrawRenderer(rend, paintMaterial, 0);

        Graphics.ExecuteCommandBuffer(command);
        command.Clear();
    }


    public void paint(Paintable paintable, Vector3 pos, float radius = 1f, float hardness = .5f, float strength = .5f, Color? color = null){
        RenderTexture mask = paintable.getMask();
        RenderTexture uvIslands = paintable.getUVIslands();
        RenderTexture extend = paintable.getExtend();
        RenderTexture support = paintable.getSupport();
        Renderer rend = paintable.getRenderer();

        paintMaterial.SetFloat(prepareUVID, 0);
        paintMaterial.SetFloat(useBrushID, 0);
        paintMaterial.SetVector(positionID, pos);
        paintMaterial.SetFloat(hardnessID, hardness);
        paintMaterial.SetFloat(strengthID, strength);
        paintMaterial.SetFloat(radiusID, radius);
        paintMaterial.SetTexture(textureID, support);
        paintMaterial.SetColor(colorID, color ?? Color.red);
        extendMaterial.SetFloat(uvOffsetID, paintable.extendsIslandOffset);
        extendMaterial.SetTexture(uvIslandsID, uvIslands);

        command.SetRenderTarget(mask);
        command.DrawRenderer(rend, paintMaterial, 0);

        command.SetRenderTarget(support);
        command.Blit(mask, support);

        command.SetRenderTarget(extend);
        command.Blit(mask, extend, extendMaterial);

        Graphics.ExecuteCommandBuffer(command);
        command.Clear();
    }

    public void paintUV(Paintable paintable, Vector2 uv, float size = .05f, float strength = .5f, Color? color = null, Texture brush = null){
        RenderTexture mask = paintable.getMask();
        RenderTexture uvIslands = paintable.getUVIslands();
        RenderTexture extend = paintable.getExtend();
        RenderTexture support = paintable.getSupport();
        Renderer rend = paintable.getRenderer();

        paintMaterial.SetFloat(prepareUVID, 0);
        paintMaterial.SetFloat(useBrushID, 1);
        paintMaterial.SetVector(painterUVID, uv);
        paintMaterial.SetFloat(strengthID, strength);
        paintMaterial.SetFloat(radiusID, size);
        paintMaterial.SetTexture(textureID, support);
        paintMaterial.SetTexture(brushTextureID, brush != null ? brush : brushTexture);
        paintMaterial.SetColor(colorID, color ?? Color.red);
        extendMaterial.SetFloat(uvOffsetID, paintable.extendsIslandOffset);
        extendMaterial.SetTexture(uvIslandsID, uvIslands);

        command.SetRenderTarget(mask);
        command.DrawRenderer(rend, paintMaterial, 0);

        command.SetRenderTarget(support);
        command.Blit(mask, support);

        command.SetRenderTarget(extend);
        command.Blit(mask, extend, extendMaterial);

        Graphics.ExecuteCommandBuffer(command);
        command.Clear();
    }

    Texture2D CreateDefaultBrushTexture(){
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        // 네모(사각) 브러쉬 — 속은 꽉 차게(균일), 가장자리만 아주 살짝 부드럽게 (흙손 느낌).
        const float edge = 0.06f;   // 작을수록 또렷한 네모. grain 없이 균일 채움 → 듬성듬성 방지.
        for (int y = 0; y < size; y++){
            for (int x = 0; x < size; x++){
                float nx = x / (size - 1f);
                float ny = y / (size - 1f);
                // 가장 가까운 변까지 거리 (0=변, 0.5=중앙) → 사각 마스크
                float dEdge = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(ny, 1f - ny));
                float alpha = Mathf.SmoothStep(0f, edge, dEdge);   // 변=0 → 안쪽=1 꽉 채움
                tex.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
        }

        tex.Apply();
        return tex;
    }

}
