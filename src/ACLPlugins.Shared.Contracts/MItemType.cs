using System.ComponentModel.DataAnnotations;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料形态：成品 / 半成品 / 原材料。
    /// </summary>
    public enum MItemType
    {
        [Display(Name = "成品")]
        Product = 0,

        [Display(Name = "半成品")]
        SemiFinished = 1,

        [Display(Name = "原材料")]
        Raw = 2
    }
}
