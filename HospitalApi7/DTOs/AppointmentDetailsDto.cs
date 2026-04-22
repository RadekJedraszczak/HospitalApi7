namespace HospitalApi7.DTOs;

public class AppointmentDetailsDto : AppointmentListDto
{
    public string PatientPhone { get; set; } = string.Empty;
    public string DoctorFullName { get; set; } = string.Empty;
    public string SpecializationName { get; set; } = string.Empty;
}

