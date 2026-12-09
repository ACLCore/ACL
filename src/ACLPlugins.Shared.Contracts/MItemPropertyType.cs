using System.ComponentModel.DataAnnotations;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料自定义属性的值类型。选项型等有目录后再加。
    /// </summary>
    public enum MItemPropertyType
    {
        [Display(Name = "文本")]
        Text = 0,

        [Display(Name = "数字")]
        Number = 1
    }
}
