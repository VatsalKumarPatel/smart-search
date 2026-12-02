namespace Clinical.Models;

public class Patient
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Status { get; set; } = "Active";
}
