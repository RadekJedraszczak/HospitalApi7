using System.Data;
using HospitalApi7.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace HospitalApi7.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AppointmentsController : ControllerBase
{
     private readonly string _connectionString;

     public AppointmentsController(IConfiguration configuration)
     {
          _connectionString = configuration.GetConnectionString("DefaultConnection")
               ?? throw new InvalidOperationException("Brak connection stringa");
     }

     [HttpGet]
     public async Task<IActionResult> GetAppointments([FromQuery] string? status, [FromQuery] string? patientLastName)
     {
          var appointments = new List<AppointmentListDto>();
          
          await using var connection = new SqlConnection(_connectionString);
          await connection.OpenAsync();
          
          var query = @"
            SELECT 
                a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, 
                p.FirstName + ' ' + p.LastName AS PatientFullName, p.Email AS PatientEmail
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            WHERE (@Status IS NULL OR a.Status = @Status)
              AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
            ORDER BY a.AppointmentDate;";
          
          await using var command = new SqlCommand(query, connection);
          
          command.Parameters.AddWithValue("@Status", string.IsNullOrEmpty(status) ? DBNull.Value : status);
          command.Parameters.AddWithValue("@PatientLastName", string.IsNullOrEmpty(patientLastName) ? DBNull.Value : patientLastName);
          
          command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
          
          await using var reader = await command.ExecuteReaderAsync();
          while (await reader.ReadAsync())
          {
              appointments.Add(new AppointmentListDto()
              {
                  IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                  AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                  Status = reader.GetString(reader.GetOrdinal("Status")),
                  Reason = reader.GetString(reader.GetOrdinal("Reason")),
                  PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                  PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail"))
              });
          }
          return  Ok(appointments);
          
     }

     [HttpGet("{idAppointment}")]
     public async Task<IActionResult> GetAppointmentDetails(int idAppointment)
     {
         await using var connection = new SqlConnection(_connectionString);
         await connection.OpenAsync();
         
         var query = @"
            SELECT 
                a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, 
                p.FirstName + ' ' + p.LastName AS PatientFullName, p.Email AS PatientEmail, p.Phone AS PatientPhone,
                d.FirstName + ' ' + d.LastName AS DoctorFullName,
                s.Name AS SpecializationName
            FROM dbo.Appointments a
            JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
            JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
            JOIN dbo.Specializations s ON s.IdSpecialization = d.IdSpecialization
            WHERE a.IdAppointment = @IdAppointment;";
         
         await using var command = new SqlCommand(query, connection);
         command.Parameters.AddWithValue("@IdAppointment", idAppointment);

         await using var reader = await command.ExecuteReaderAsync();
     }
}