using UnityEngine;
using UnityEngine.UI;
namespace LittleArk.UIVFX {
    [AddComponentMenu("")]
    public sealed class LifeDeliveryUIParticleGraphic : MaskableGraphic {
        private ParticleSystem.Particle[] particles;
        private int count;
        public void SetParticles(ParticleSystem.Particle[] data,int length) {
            particles=data; count=data==null?0:Mathf.Clamp(length,0,data.Length); SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh) {
            vh.Clear(); if(particles==null) return;
            for(int i=0;i<count;i++) {
                var p=particles[i]; if(p.startColor.a==0) continue;
                Vector3 c=p.position; float h=p.startSize*.5f;
                Color32 col=(Color32)((Color)p.startColor*color);
                int index=vh.currentVertCount;
                vh.AddVert(c+new Vector3(-h,-h,0),col,new Vector2(0,0));
                vh.AddVert(c+new Vector3(-h,h,0),col,new Vector2(0,1));
                vh.AddVert(c+new Vector3(h,h,0),col,new Vector2(1,1));
                vh.AddVert(c+new Vector3(h,-h,0),col,new Vector2(1,0));
                vh.AddTriangle(index,index+1,index+2); vh.AddTriangle(index,index+2,index+3);
            }
        }
    }
}
