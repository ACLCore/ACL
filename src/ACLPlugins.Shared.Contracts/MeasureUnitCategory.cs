using System.ComponentModel.DataAnnotations;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 计量单位类别
    /// </summary>
    public enum MeasureUnitCategory
    {
        [Display(Name = "数量")]
        Quantity = 0,

        [Display(Name = "重量")]
        Weight = 1,

        [Display(Name = "长度")]
        Length = 2,

        [Display(Name = "面积")]
        Area = 3,

        [Display(Name = "体积")]
        Volume = 4,

        [Display(Name = "时间")]
        Time = 5,

        [Display(Name = "其它")]
        Other = 99
    }

}
