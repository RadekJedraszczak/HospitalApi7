using System.Data;
using HospitalApi7.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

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

         if (await reader.ReadAsync())
         {
             var appointment = new AppointmentDetailsDto()
             {
                 IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                 AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                 Status = reader.GetString(reader.GetOrdinal("Status")),
                 Reason = reader.GetString(reader.GetOrdinal("Reason")),
                 PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                 PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
                 PatientPhone = reader.GetString(reader.GetOrdinal("PatientPhone")),
                 DoctorFullName = reader.GetString(reader.GetOrdinal("DoctorFullName")),
                 SpecializationName = reader.GetString(reader.GetOrdinal("SpecializationName"))
             };
             return Ok(appointment);
             }
     return NotFound($"Wizyta z ID {idAppointment} nie znaleziona");
     }
     [HttpPost]
    public async Task<IActionResult> CreateAppointment([FromBody] CreateAppointmentRequestDto request)
    {
        if (request.AppointmentDate <= DateTime.Now)
            return BadRequest("Termin wizyty nie może być w przeszłości.");
            
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 250)
            return BadRequest("Opis wizyty nie może być pusty i musi mieć maksymalnie 250 znaków.");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        
        var checkUsersQuery = @"
            SELECT 
                (SELECT COUNT(1) FROM dbo.Patients WHERE IdPatient = @IdPatient) AS PatientExists,
                (SELECT COUNT(1) FROM dbo.Doctors WHERE IdDoctor = @IdDoctor) AS DoctorExists";
        
        await using var checkUsersCmd = new SqlCommand(checkUsersQuery, connection);
        checkUsersCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        checkUsersCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);

        await using (var reader = await checkUsersCmd.ExecuteReaderAsync())
        {
            await reader.ReadAsync();
            if (reader.GetInt32(0) == 0) return BadRequest("Pacjent nie istnieje.");
            if (reader.GetInt32(1) == 0) return BadRequest("Lekarz nie istnieje.");
        }
        
        var conflictQuery = "SELECT COUNT(1) FROM dbo.Appointments WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate";
        await using var conflictCmd = new SqlCommand(conflictQuery, connection);
        conflictCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        conflictCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        
        var existingAppointments = (int)(await conflictCmd.ExecuteScalarAsync() ?? 0);
        if (existingAppointments > 0)
            return Conflict("Lekarz ma już zaplanowaną wizytę w tym terminie.");
        
        var insertQuery = @"
            INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Reason, Status)
            VALUES (@IdPatient, @IdDoctor, @AppointmentDate, @Reason, 'Scheduled');
            SELECT CAST(SCOPE_IDENTITY() as int);";

        await using var insertCmd = new SqlCommand(insertQuery, connection);
        insertCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        insertCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        insertCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        insertCmd.Parameters.AddWithValue("@Reason", request.Reason);
        
        var newId = (int)(await insertCmd.ExecuteScalarAsync() ?? 0);

        return CreatedAtAction(nameof(GetAppointmentDetails), new { idAppointment = newId }, request);
    }

    [HttpPut("{idAppointment}")]
    public async Task<IActionResult> UpdateAppointment(int idAppointment,
        [FromBody] UpdateAppointmentRequestDto request)
    {
        var validStatuses = new[] { "Sheduled", "Completed", "Cancelled" };
        if (!validStatuses.Contains(request.Status))
            return BadRequest("Nieprawidłowy status wizyty");

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var currentQuery = "SELECT Status, AppointmentDate FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var currentCmd = new SqlCommand(currentQuery, connection);
        currentCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);
        
        string currentStatus;
        DateTime currentDate;

        await using (var reader = await currentCmd.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync())
                return NotFound("Wizyta nie istnieje.");

            currentStatus = reader.GetString(0);
            currentDate = reader.GetDateTime(1);
        }

        // 2. Reguły biznesowe
        if (currentStatus == "Completed" && currentDate != request.AppointmentDate)
            return Conflict("Nie można zmienić terminu zakończonej wizyty.");

        // Sprawdzenie konfliktu terminu dla lekarza (jeśli data się zmieniła)
        if (currentDate != request.AppointmentDate)
        {
            var conflictQuery = "SELECT COUNT(1) FROM dbo.Appointments WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate AND IdAppointment != @IdAppointment";
            await using var conflictCmd = new SqlCommand(conflictQuery, connection);
            conflictCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
            conflictCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
            conflictCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);

            if ((int)(await conflictCmd.ExecuteScalarAsync() ?? 0) > 0)
                return Conflict("Lekarz ma już zaplanowaną wizytę w tym terminie.");
        }

        // 3. Aktualizacja
        var updateQuery = @"
            UPDATE dbo.Appointments 
            SET IdPatient = @IdPatient, IdDoctor = @IdDoctor, AppointmentDate = @AppointmentDate, 
                Status = @Status, Reason = @Reason
            WHERE IdAppointment = @IdAppointment";

        await using var updateCmd = new SqlCommand(updateQuery, connection);
        updateCmd.Parameters.AddWithValue("@IdPatient", request.IdPatient);
        updateCmd.Parameters.AddWithValue("@IdDoctor", request.IdDoctor);
        updateCmd.Parameters.AddWithValue("@AppointmentDate", request.AppointmentDate);
        updateCmd.Parameters.AddWithValue("@Status", request.Status);
        updateCmd.Parameters.AddWithValue("@Reason", request.Reason);
        updateCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);

        await updateCmd.ExecuteNonQueryAsync();

        return Ok();
    }

    [HttpDelete("{idAppointment}")]
    public async Task<IActionResult> DeleteAppointment(int idAppointment)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var statusQuery = "SELECT Status FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var statusCmd = new SqlCommand(statusQuery, connection);
        statusCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);

        var status = (string?)(await statusCmd.ExecuteScalarAsync());
        
        if (status == null)
            return NotFound("Wizyta nie istnieje");

        if (status == "Completed")
            return Conflict("Nie można usunąć zakończonej wizyty.");

        var deleteQuery = "DELETE FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
        await using var deleteCmd = new SqlCommand(deleteQuery, connection);
        deleteCmd.Parameters.AddWithValue("@IdAppointment", idAppointment);

        await deleteCmd.ExecuteNonQueryAsync();
        
        return NoContent();
    }
}