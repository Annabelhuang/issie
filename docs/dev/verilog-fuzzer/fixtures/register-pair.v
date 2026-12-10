
module main (
	clk,
	D,
	EN,
	QE,
	Q);
input bit clk;
bit STATE_Q;
bit STATE_QE;
input bit D;
input bit EN;
output bit Q;
output bit QE;

always_ff @(posedge clk) STATE_Q <= D;
always_ff @(posedge clk) STATE_QE <= EN ? D : STATE_QE;
assign QE = STATE_QE;
assign Q = STATE_Q;



endmodule
