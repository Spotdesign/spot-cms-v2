// mediaNode.cs — put this on an Image or RawImage that should show a CMS image. Whatever is in the
// scene stays as the placeholder when the field is empty.

using UnityEngine;
using UnityEngine.UI;

namespace SpotCMS
{
    [DisallowMultipleComponent]
    public class mediaNode : contentNode
    {
        private RawImage _raw;
        private Image _image;
        private Texture _placeholderTexture;
        private Sprite _placeholderSprite, _sprite;
        private bool _found;

        public override string FieldType => "image";

        protected override void Apply(appAdmin admin, AssetRecord asset)
        {
            if (!_found)
            {
                _found = true;
                _raw = GetComponent<RawImage>();
                _image = GetComponent<Image>();
                if (_raw != null) _placeholderTexture = _raw.texture;
                else if (_image != null) _placeholderSprite = _image.sprite;
                else Debug.LogWarning("[CMS] mediaNode needs an Image or RawImage: " + Key, this);
            }

            var texture = asset != null ? admin.GetTexture(asset.Id) : null;
            if (_raw != null) _raw.texture = texture != null ? texture : _placeholderTexture;
            else if (_image != null)
            {
                if (texture != null && _sprite != null && _sprite.texture == texture) return;
                if (_sprite != null) Destroy(_sprite);
                _sprite = texture == null ? null : Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                _image.sprite = _sprite != null ? _sprite : _placeholderSprite;
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_sprite != null) Destroy(_sprite);
        }
    }
}
