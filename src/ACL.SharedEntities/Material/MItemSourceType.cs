using System.ComponentModel.DataAnnotations;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 物料来源：外购 / 自制 / 外协。
    /// </summary>
    public enum MItemSourceType
    {
        [Display(Name = "外购")]
        Outsourcing = 0,

        [Display(Name = "自制")]
        SelfMade = 1,

        [Display(Name = "外协")]
        OutMade = 2
    }
}
