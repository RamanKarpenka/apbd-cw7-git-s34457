using ClinicApi.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace ClinicApi.Controllers;

[ApiController]
[Route("api/appointments")]
public class AppointmentsController : ControllerBase
{
    private readonly string _connectionString;

    public AppointmentsController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")!;
    }
    
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] string? patientLastName)
    {
        var result = new List<AppointmentListDto>();

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT
                a.IdAppointment,
                a.AppointmentDate,
                a.Status,
                a.Reason,
                p.FirstName + ' ' + p.LastName AS PatientFullName,
                p.Email AS PatientEmail
            FROM Appointments a
            JOIN Patients p ON p.IdPatient = a.IdPatient
            WHERE (@Status IS NULL OR a.Status = @Status)
              AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
            ORDER BY a.AppointmentDate
            """, connection);

        command.Parameters.AddWithValue("@Status", (object?)status ?? DBNull.Value);
        command.Parameters.AddWithValue("@PatientLastName", (object?)patientLastName ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                Status = reader.GetString(reader.GetOrdinal("Status")),
                Reason = reader.GetString(reader.GetOrdinal("Reason")),
                PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail"))
            });
        }

        return Ok(result);
    }
    
    [HttpGet("{idAppointment:int}")]
    public async Task<IActionResult> GetById(int idAppointment)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT
                a.IdAppointment,
                a.AppointmentDate,
                a.Status,
                a.Reason,
                a.InternalNotes,
                a.CreatedAt,
                p.FirstName + ' ' + p.LastName AS PatientFullName,
                p.Email AS PatientEmail,
                p.PhoneNumber AS PatientPhone,
                d.FirstName + ' ' + d.LastName AS DoctorFullName,
                d.LicenseNumber,
                s.Name AS Specialization
            FROM Appointments a
            JOIN Patients p ON p.IdPatient = a.IdPatient
            JOIN Doctors d ON d.IdDoctor = a.IdDoctor
            JOIN Specializations s ON s.IdSpecialization = d.IdSpecialization
            WHERE a.IdAppointment = @IdAppointment
            """, connection);

        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return NotFound(new ErrorResponseDto { Message = $"Appointment {idAppointment} not found." });

        return Ok(new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
            AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
            Status = reader.GetString(reader.GetOrdinal("Status")),
            Reason = reader.GetString(reader.GetOrdinal("Reason")),
            InternalNotes = reader.IsDBNull(reader.GetOrdinal("InternalNotes"))
                ? null : reader.GetString(reader.GetOrdinal("InternalNotes")),
            CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt")),
            PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
            PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
            PatientPhone = reader.GetString(reader.GetOrdinal("PatientPhone")),
            DoctorFullName = reader.GetString(reader.GetOrdinal("DoctorFullName")),
            LicenseNumber = reader.GetString(reader.GetOrdinal("LicenseNumber")),
            Specialization = reader.GetString(reader.GetOrdinal("Specialization"))
        });
    }
    
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAppointmentRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Length > 250)
            return BadRequest(new ErrorResponseDto { Message = "Reason is required and must be at most 250 characters." });

        if (dto.AppointmentDate <= DateTime.UtcNow)
            return BadRequest(new ErrorResponseDto { Message = "Appointment date must be in the future." });

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        
        await using var checkPatient = new SqlCommand(
            "SELECT IsActive FROM Patients WHERE IdPatient = @Id", connection);
        checkPatient.Parameters.AddWithValue("@Id", dto.IdPatient);
        var patientActive = await checkPatient.ExecuteScalarAsync();
        if (patientActive == null)
            return NotFound(new ErrorResponseDto { Message = "Patient not found." });
        if ((bool)patientActive == false)
            return BadRequest(new ErrorResponseDto { Message = "Patient is not active." });
        
        await using var checkDoctor = new SqlCommand(
            "SELECT IsActive FROM Doctors WHERE IdDoctor = @Id", connection);
        checkDoctor.Parameters.AddWithValue("@Id", dto.IdDoctor);
        var doctorActive = await checkDoctor.ExecuteScalarAsync();
        if (doctorActive == null)
            return NotFound(new ErrorResponseDto { Message = "Doctor not found." });
        if ((bool)doctorActive == false)
            return BadRequest(new ErrorResponseDto { Message = "Doctor is not active." });
        
        await using var checkConflict = new SqlCommand("""
            SELECT COUNT(1) FROM Appointments
            WHERE IdDoctor = @IdDoctor
              AND AppointmentDate = @AppointmentDate
              AND Status = 'Scheduled'
            """, connection);
        checkConflict.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        checkConflict.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        var conflict = (int)(await checkConflict.ExecuteScalarAsync())!;
        if (conflict > 0)
            return Conflict(new ErrorResponseDto { Message = "Doctor already has an appointment at this time." });
        
        await using var insert = new SqlCommand("""
            INSERT INTO Appointments (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
            OUTPUT INSERTED.IdAppointment
            VALUES (@IdPatient, @IdDoctor, @AppointmentDate, 'Scheduled', @Reason)
            """, connection);
        insert.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        insert.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        insert.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        insert.Parameters.AddWithValue("@Reason", dto.Reason);

        var newId = (int)(await insert.ExecuteScalarAsync())!;
        return CreatedAtAction(nameof(GetById), new { idAppointment = newId }, new { idAppointment = newId });
    }
    
    [HttpPut("{idAppointment:int}")]
    public async Task<IActionResult> Update(int idAppointment, [FromBody] UpdateAppointmentRequestDto dto)
    {
        var allowedStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
        if (!allowedStatuses.Contains(dto.Status))
            return BadRequest(new ErrorResponseDto { Message = "Invalid status." });

        if (string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Length > 250)
            return BadRequest(new ErrorResponseDto { Message = "Reason is required and must be at most 250 characters." });

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        
        await using var checkAppt = new SqlCommand(
            "SELECT Status, AppointmentDate FROM Appointments WHERE IdAppointment = @Id", connection);
        checkAppt.Parameters.AddWithValue("@Id", idAppointment);
        await using var apptReader = await checkAppt.ExecuteReaderAsync();
        if (!await apptReader.ReadAsync())
            return NotFound(new ErrorResponseDto { Message = $"Appointment {idAppointment} not found." });

        var currentStatus = apptReader.GetString(0);
        var currentDate = apptReader.GetDateTime(1);
        await apptReader.CloseAsync();
        
        if (currentStatus == "Completed" && dto.AppointmentDate != currentDate)
            return Conflict(new ErrorResponseDto { Message = "Cannot change date of a completed appointment." });

        await using var checkPatient = new SqlCommand(
            "SELECT IsActive FROM Patients WHERE IdPatient = @Id", connection);
        checkPatient.Parameters.AddWithValue("@Id", dto.IdPatient);
        var patientActive = await checkPatient.ExecuteScalarAsync();
        if (patientActive == null)
            return NotFound(new ErrorResponseDto { Message = "Patient not found." });
        if ((bool)patientActive == false)
            return BadRequest(new ErrorResponseDto { Message = "Patient is not active." });
        
        await using var checkDoctor = new SqlCommand(
            "SELECT IsActive FROM Doctors WHERE IdDoctor = @Id", connection);
        checkDoctor.Parameters.AddWithValue("@Id", dto.IdDoctor);
        var doctorActive = await checkDoctor.ExecuteScalarAsync();
        if (doctorActive == null)
            return NotFound(new ErrorResponseDto { Message = "Doctor not found." });
        if ((bool)doctorActive == false)
            return BadRequest(new ErrorResponseDto { Message = "Doctor is not active." });
        
        await using var checkConflict = new SqlCommand("""
            SELECT COUNT(1) FROM Appointments
            WHERE IdDoctor = @IdDoctor
              AND AppointmentDate = @AppointmentDate
              AND Status = 'Scheduled'
              AND IdAppointment <> @IdAppointment
            """, connection);
        checkConflict.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        checkConflict.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        checkConflict.Parameters.AddWithValue("@IdAppointment", idAppointment);
        var conflict = (int)(await checkConflict.ExecuteScalarAsync())!;
        if (conflict > 0)
            return Conflict(new ErrorResponseDto { Message = "Doctor already has an appointment at this time." });
        
        await using var update = new SqlCommand("""
            UPDATE Appointments
            SET IdPatient = @IdPatient,
                IdDoctor = @IdDoctor,
                AppointmentDate = @AppointmentDate,
                Status = @Status,
                Reason = @Reason,
                InternalNotes = @InternalNotes
            WHERE IdAppointment = @IdAppointment
            """, connection);
        update.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        update.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        update.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        update.Parameters.AddWithValue("@Status", dto.Status);
        update.Parameters.AddWithValue("@Reason", dto.Reason);
        update.Parameters.AddWithValue("@InternalNotes", (object?)dto.InternalNotes ?? DBNull.Value);
        update.Parameters.AddWithValue("@IdAppointment", idAppointment);
        await update.ExecuteNonQueryAsync();

        return Ok();
    }

    [HttpDelete("{idAppointment:int}")]
    public async Task<IActionResult> Delete(int idAppointment)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var check = new SqlCommand(
            "SELECT Status FROM Appointments WHERE IdAppointment = @Id", connection);
        check.Parameters.AddWithValue("@Id", idAppointment);
        var status = await check.ExecuteScalarAsync();

        if (status == null)
            return NotFound(new ErrorResponseDto { Message = $"Appointment {idAppointment} not found." });

        if (status.ToString() == "Completed")
            return Conflict(new ErrorResponseDto { Message = "Cannot delete a completed appointment." });

        await using var delete = new SqlCommand(
            "DELETE FROM Appointments WHERE IdAppointment = @Id", connection);
        delete.Parameters.AddWithValue("@Id", idAppointment);
        await delete.ExecuteNonQueryAsync();

        return NoContent();
    }
}